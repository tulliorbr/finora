using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Application.Jobs;
using Finora.Application.Ledger;
using Finora.Application.Transactions;
using Finora.Domain.Accounts;
using Finora.Domain.Categories;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Monetary;
using Finora.Domain.Transactions;
using Finora.Domain.Workspaces;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Imports;

public sealed record ImportRowChange(Guid RowId, bool? Include, Guid? CategoryId);

public sealed record ImportSummary(int Total, int New, int Duplicates, int PossibleDuplicates, int Invalid, int Included, decimal IncludedInflows, decimal IncludedOutflows, int Imported);

/// <summary>Test seam for AC-014-07 (fault injection during confirmation). Production registers a no-op.</summary>
public interface IImportConfirmHook
{
    void BeforeRow(int index);
}

public sealed class NoopImportConfirmHook : IImportConfirmHook
{
    public void BeforeRow(int index)
    {
    }
}

/// <summary>CSV import workflow (SPEC-014).</summary>
public sealed class ImportService(
    IFinoraDb db,
    ILedgerStore store,
    RequestContext ctx,
    WorkspaceClock clock,
    CommandRunner runner,
    JobQueue jobs,
    LedgerPoster poster,
    TransactionService transactions,
    IImportConfirmHook hook)
{
    public const string ParseJob = "import.parse";
    public const string ValidateJob = "import.validate";
    public const string ConfirmJob = "import.confirm";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ------------------------------------------------------------------ commands

    /// <summary>BR-014-01: create batch and enqueue detection.</summary>
    public async Task<Guid> UploadAsync(Guid accountId, string fileName, byte[] content, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        if (content.Length > CsvParsing.MaxBytes)
        {
            throw new BusinessRuleException(ErrorCodes.FileTooLarge, "Arquivo maior que 5 MB.", "file");
        }

        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext is not (".csv" or ".txt"))
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Envie um arquivo .csv ou .txt.", "file");
        }

        var account = await db.FinancialAccounts.SingleOrDefaultAsync(a => a.Id == accountId, ct) ?? throw new NotFoundException("Conta", "accountId");
        account.EnsureActive();
        var batch = new ImportBatch
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = ctx.WorkspaceId,
            AccountId = accountId,
            Status = ImportStatus.Uploaded,
            FileName = Path.GetFileName(fileName)[..Math.Min(255, Path.GetFileName(fileName).Length)],
            FileContent = content,
            CreatedBy = ctx.UserId,
            CreatedAt = clock.Now,
            ExpiresAt = clock.Now + ImportBatch.PreviewLifetime,
        };
        db.ImportBatches.Add(batch);
        jobs.Enqueue(ParseJob, new { batchId = batch.Id });
        await db.SaveChangesAsync(ct);
        return batch.Id;
    }

    public async Task<ImportBatch> SetMappingAsync(Guid batchId, int expectedVersion, ImportMapping mapping, bool saveProfile, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        var batch = await LoadAsync(batchId, expectedVersion, ct);
        if (batch.Status is not (ImportStatus.Parsed or ImportStatus.PreviewReady))
        {
            throw new BusinessRuleException(ErrorCodes.InvalidImportState, "O lote não aceita novo mapeamento neste estado.", "importId");
        }

        var detection = Detection(batch);
        mapping.Validate(detection.ColumnCount);
        batch.Mapping = JsonSerializer.Serialize(mapping, Json);
        batch.Status = ImportStatus.Validating;
        batch.Version++;
        if (saveProfile)
        {
            await SaveProfileAsync(batch.AccountId, detection, mapping, ct);
        }

        jobs.Enqueue(ValidateJob, new { batchId });
        await db.SaveChangesAsync(ct);
        return batch;
    }

    public async Task<ImportBatch> UpdateRowsAsync(Guid batchId, int expectedVersion, IReadOnlyList<ImportRowChange> changes, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        var batch = await LoadAsync(batchId, expectedVersion, ct);
        RequireState(batch, ImportStatus.PreviewReady);
        if (changes.Count > 1000)
        {
            throw new ValidationException(ErrorCodes.LimitExceeded, "No máximo 1000 alterações por chamada.", "rows");
        }

        var ids = changes.Select(c => c.RowId).ToList();
        var rows = await db.ImportRows.Where(r => r.BatchId == batchId && ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var categoryIds = changes.Where(c => c.CategoryId is not null).Select(c => c.CategoryId!.Value).Distinct().ToList();
        var categories = await db.Categories.Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        foreach (var change in changes)
        {
            var row = rows.GetValueOrDefault(change.RowId) ?? throw new NotFoundException("Linha de importação", "rowId");
            if (change.Include is { } include)
            {
                if (include && row.Classification is ImportRowClassification.Duplicate or ImportRowClassification.Invalid)
                {
                    throw new BusinessRuleException(ErrorCodes.ImportRowNotIncludable, "Linhas duplicadas ou inválidas não podem ser incluídas.", "include");
                }

                row.Include = include;
            }

            if (change.CategoryId is { } catId)
            {
                var cat = categories.GetValueOrDefault(catId) ?? throw new NotFoundException("Categoria", "categoryId");
                var expected = row.Amount > 0 ? CategoryKind.Income : CategoryKind.Expense;
                if (cat.Kind != expected || cat.Status != ResourceStatus.Active)
                {
                    throw new BusinessRuleException(ErrorCodes.CategoryKindMismatch, "Categoria incompatível com o tipo da linha ou arquivada.", "categoryId");
                }

                row.CategoryId = catId;
            }
        }

        batch.Version++;
        await db.SaveChangesAsync(ct);
        return batch;
    }

    /// <summary>BR-014-40: idempotent confirmation; heavy work happens in the job (single DB transaction).</summary>
    public async Task<CommandResult> ConfirmAsync(Guid batchId, Guid idempotencyKey, int expectedVersion, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("confirmImport", idempotencyKey, new { batchId, expectedVersion }, async (op, c) =>
        {
            var batch = await LoadAsync(batchId, expectedVersion, c);
            RequireState(batch, ImportStatus.PreviewReady);
            batch.Status = ImportStatus.Importing;
            batch.Version++;
            jobs.Enqueue(ConfirmJob, new { batchId });
            return (batch.Id, new AuditEntry("ImportBatch", batch.Id, new { batch.RowCount }));
        }, ct);
    }

    public async Task<ImportBatch> CancelAsync(Guid batchId, int expectedVersion, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        var batch = await LoadAsync(batchId, expectedVersion, ct);
        if (batch.Status is not (ImportStatus.Uploaded or ImportStatus.Parsed or ImportStatus.PreviewReady))
        {
            throw new BusinessRuleException(ErrorCodes.InvalidImportState, "O lote não pode ser cancelado neste estado.", "importId");
        }

        batch.Status = ImportStatus.Cancelled;
        batch.FileContent = null;
        batch.Version++;
        await db.ImportRows.Where(r => r.BatchId == batchId).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        return batch;
    }

    // ------------------------------------------------------------------ job steps

    /// <summary>Detects encoding/separator/header; applies a saved profile when the header matches (BR-014-11).</summary>
    public async Task ParseAsync(Guid batchId, CancellationToken ct)
    {
        var batch = await db.ImportBatches.SingleAsync(b => b.Id == batchId, ct);
        if (batch.Status != ImportStatus.Uploaded)
        {
            return;
        }

        ImportDetection detection;
        List<string[]> rows;
        try
        {
            detection = CsvParsing.Detect(batch.FileContent ?? []);
            var (text, _) = CsvParsing.Decode(batch.FileContent ?? []);
            rows = CsvParsing.Parse(text, detection.Separator);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidFile, "Arquivo ilegível.");
        }

        var dataRows = rows.Count(r => !CsvParsing.IsComment(r)) - (detection.HasHeader ? 1 : 0);
        if (dataRows <= 0)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidFile, "Arquivo sem linhas de dados.");
        }

        if (dataRows > CsvParsing.MaxRows)
        {
            throw new BusinessRuleException(ErrorCodes.TooManyRows, $"Arquivo com mais de {CsvParsing.MaxRows} linhas.");
        }

        batch.Detected = JsonSerializer.Serialize(detection, Json);
        batch.Sample = JsonSerializer.Serialize(rows.Where(r => !CsvParsing.IsComment(r)).Take(11).ToList(), Json);
        batch.RowCount = dataRows;
        batch.Status = ImportStatus.Parsed;
        batch.Version++;

        var signature = CsvParsing.HeaderSignature(detection.Header);
        var profile = await db.ImportProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.AccountId == batch.AccountId && p.HeaderSignature == signature, ct);
        if (detection.HasHeader && profile is not null)
        {
            batch.Mapping = profile.Mapping;
            batch.Status = ImportStatus.Validating;
            jobs.Enqueue(ValidateJob, new { batchId });
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Applies the mapping to every row, classifies duplicates and suggests categories (BR-014-20..32).</summary>
    public async Task ValidateAsync(Guid batchId, CancellationToken ct)
    {
        var batch = await db.ImportBatches.SingleAsync(b => b.Id == batchId, ct);
        if (batch.Status != ImportStatus.Validating)
        {
            return;
        }

        var mapping = JsonSerializer.Deserialize<ImportMapping>(batch.Mapping!, Json)!;
        var detection = Detection(batch);
        var (text, _) = CsvParsing.Decode(batch.FileContent ?? [], mapping.Encoding);
        var all = CsvParsing.Parse(text, mapping.Separator ?? detection.Separator);
        var today = clock.Today(ctx.Workspace.TimeZone);

        await db.ImportRows.Where(r => r.BatchId == batchId).ExecuteDeleteAsync(ct);
        var rows = new List<ImportRow>();
        foreach (var (line, cells) in CsvParsing.DataRows(all, mapping))
        {
            var row = new ImportRow { Id = Guid.CreateVersion7(), WorkspaceId = batch.WorkspaceId, BatchId = batchId, LineNumber = line, Raw = JsonSerializer.Serialize(cells, Json) };
            try
            {
                var parsed = CsvParsing.ParseRow(cells, mapping, today);
                row.Date = parsed.Date;
                row.Amount = parsed.Amount;
                row.Description = parsed.Description;
                row.ExternalId = parsed.ExternalId;
                row.Fingerprint = CsvParsing.Fingerprint(batch.AccountId, parsed.Date, parsed.Amount, CsvParsing.NormalizeDescription(parsed.Description));
                row.Error = parsed.Truncated ? "Descrição truncada em 200 caracteres." : null;
            }
            catch (ValidationException ex)
            {
                row.Classification = ImportRowClassification.Invalid;
                row.Error = ex.Message[..Math.Min(300, ex.Message.Length)];
            }

            rows.Add(row);
        }

        await ClassifyAsync(batch.AccountId, rows, ct);
        await SuggestCategoriesAsync(batch.AccountId, rows, ct);
        db.ImportRows.AddRange(rows);
        batch.RowCount = rows.Count;
        batch.Status = ImportStatus.PreviewReady;
        batch.Version++;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Rows written per SaveChanges during confirmation (memory bound, not a transaction boundary).</summary>
    public const int ConfirmChunkSize = 5000;

    /// <summary>Per-command timeout for the confirmation job (the API's interactive requests keep the default).</summary>
    public static readonly TimeSpan ConfirmCommandTimeout = TimeSpan.FromMinutes(5);

    /// <summary>BR-014-41: all transactions, entries, balances and audit in ONE database transaction.</summary>
    public async Task ExecuteConfirmAsync(Guid batchId, CancellationToken ct)
    {
        // Background job: 20,000 rows can exceed Npgsql's 30 s default command timeout on slower hardware,
        // which would roll back a valid import. Interactive requests keep the default.
        db.Database.SetCommandTimeout(ConfirmCommandTimeout);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        var batch = await db.ImportBatches.SingleAsync(b => b.Id == batchId, ct);
        if (batch.Status != ImportStatus.Importing)
        {
            return;
        }

        var rows = await db.ImportRows.Where(r => r.BatchId == batchId && r.Classification != ImportRowClassification.Invalid).OrderBy(r => r.LineNumber).ToListAsync(ct);
        await store.LockEntitiesAsync(ctx.WorkspaceId, [batch.AccountId], [], exclusive: true, ct);

        // The ledger may have changed since the preview: re-run duplicate detection, keeping user choices where still allowed.
        var choices = rows.ToDictionary(r => r.Id, r => r.Include);
        await ClassifyAsync(batch.AccountId, rows, ct);
        foreach (var r in rows)
        {
            r.Include = r.Classification != ImportRowClassification.Duplicate && choices[r.Id];
        }

        var included = rows.Where(r => r.Include).ToList();
        var account = await transactions.LoadAccountRefAsync(batch.AccountId, "accountId", ct);
        var categoryIds = included.Select(r => r.CategoryId!.Value).Distinct().ToList();
        var categories = await db.Categories.Where(c => categoryIds.Contains(c.Id))
            .Select(c => new CategoryRef(c.Id, c.LedgerAccountId, c.Kind, c.Status == ResourceStatus.Active))
            .ToDictionaryAsync(c => c.Id, ct);
        var op = runner.OperationContext();

        // Persist the re-classification, then write in chunks with a cleared change tracker: one SaveChanges for
        // 20,000 rows (NFR-PERF-06) exhausted a 512 MB API. Still ONE database transaction, so all-or-nothing holds.
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var imported = 0;
        foreach (var chunk in included.Chunk(ConfirmChunkSize))
        {
            var drafts = new List<JournalEntryDraft>(chunk.Length);
            var created = new List<Transaction>(chunk.Length);
            foreach (var r in chunk)
            {
                hook.BeforeRow(imported + created.Count);
                var type = r.Amount > 0 ? TransactionType.Income : TransactionType.Expense;
                var (t, draft) = Transaction.CreateIncomeOrExpense(
                    ctx.WorkspaceId, ctx.Currency, type, settled: true, r.Description!, null, new Money(Math.Abs(r.Amount!.Value), ctx.Currency),
                    account, categories[r.CategoryId!.Value], r.Date, null, r.Date, op, TransactionOrigin.Import);
                t.SetImportOrigin(TransactionOrigin.Import, r.Id, r.ExternalId, r.Fingerprint);
                db.Transactions.Add(t);
                drafts.Add(draft!);
                created.Add(t);
            }

            var entries = await poster.PostAsync(drafts, op, ct);
            for (var i = 0; i < created.Count; i++)
            {
                created[i].MarkSettlementEntry(entries[i].Id);
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            imported += created.Count;
        }

        batch = await db.ImportBatches.SingleAsync(b => b.Id == batchId, ct);
        batch.Status = ImportStatus.Completed;
        batch.ImportedCount = imported;
        batch.CompletedAt = clock.Now;
        batch.Version++;
        db.AuditEvents.Add(Domain.Audit.AuditEvent.Create(ctx.WorkspaceId, ctx.UserId, "importCompleted", "ImportBatch", batch.Id, JsonSerializer.Serialize(new { imported }), ctx.CorrelationId, clock.Now));
        await db.SaveChangesAsync(ct);

        // The postings_balanced trigger is DEFERRABLE INITIALLY DEFERRED. Left for COMMIT, its per-row checks run
        // under the connection-string timeout, not the one above; firing them here keeps them under this job's budget.
        await db.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE", ct);
        await tx.CommitAsync(ct);
        FinoraMetrics.ImportRows.Add(imported, new KeyValuePair<string, object?>("classification", "imported"));
        var skipped = rows.Count - imported;
        if (skipped > 0)
        {
            FinoraMetrics.ImportRows.Add(skipped, new KeyValuePair<string, object?>("classification", "skipped"));
        }
    }

    public async Task MarkFailedAsync(Guid batchId, string error, CancellationToken ct)
    {
        var batch = await db.ImportBatches.SingleOrDefaultAsync(b => b.Id == batchId, ct);
        if (batch is null || batch.Status is ImportStatus.Completed or ImportStatus.Cancelled)
        {
            return;
        }

        batch.Status = ImportStatus.Failed;
        batch.Error = error[..Math.Min(1000, error.Length)];
        batch.Version++;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>BR-014-43 retention: expire stale batches and purge file content.</summary>
    public async Task<int> ExpireAsync(CancellationToken ct)
    {
        var now = clock.Now;
        var stale = await db.ImportBatches.IgnoreQueryFilters()
            .Where(b => b.ExpiresAt < now && (b.Status == ImportStatus.Uploaded || b.Status == ImportStatus.Parsed || b.Status == ImportStatus.PreviewReady))
            .ToListAsync(ct);
        foreach (var b in stale)
        {
            b.Status = ImportStatus.Expired;
            b.FileContent = null;
            b.Version++;
        }

        var ids = stale.Select(b => b.Id).ToList();
        await db.ImportRows.IgnoreQueryFilters().Where(r => ids.Contains(r.BatchId)).ExecuteDeleteAsync(ct);
        var cutoff = now.AddDays(-30);
        await db.ImportBatches.IgnoreQueryFilters().Where(b => b.CompletedAt < cutoff && b.FileContent != null)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.FileContent, (byte[]?)null), ct);
        await db.SaveChangesAsync(ct);
        return stale.Count;
    }

    // ------------------------------------------------------------------ queries

    public Task<ImportBatch?> FindAsync(Guid id, CancellationToken ct) =>
        db.ImportBatches.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id, ct);

    public async Task<IReadOnlyList<ImportBatch>> ListAsync(CancellationToken ct) =>
        await db.ImportBatches.AsNoTracking().OrderByDescending(b => b.CreatedAt).Take(200).ToListAsync(ct);

    public async Task<IReadOnlyList<ImportRow>> RowsAsync(Guid batchId, IReadOnlyList<ImportRowClassification>? classifications, CancellationToken ct)
    {
        var q = db.ImportRows.AsNoTracking().Where(r => r.BatchId == batchId);
        if (classifications is { Count: > 0 })
        {
            q = q.Where(r => classifications.Contains(r.Classification));
        }

        return await q.OrderBy(r => r.LineNumber).ToListAsync(ct);
    }

    public async Task<ImportSummary> SummaryAsync(ImportBatch batch, CancellationToken ct)
    {
        var rows = await db.ImportRows.AsNoTracking().Where(r => r.BatchId == batch.Id)
            .GroupBy(r => new { r.Classification, r.Include })
            .Select(g => new { g.Key.Classification, g.Key.Include, Count = g.Count(), In = g.Where(r => r.Amount > 0).Sum(r => r.Amount) ?? 0m, Out = g.Where(r => r.Amount < 0).Sum(r => -r.Amount) ?? 0m })
            .ToListAsync(ct);
        int C(ImportRowClassification c) => rows.Where(r => r.Classification == c).Sum(r => r.Count);
        var inc = rows.Where(r => r.Include).ToList();
        return new ImportSummary(rows.Sum(r => r.Count), C(ImportRowClassification.New), C(ImportRowClassification.Duplicate), C(ImportRowClassification.PossibleDuplicate), C(ImportRowClassification.Invalid), inc.Sum(r => r.Count), inc.Sum(r => r.In), inc.Sum(r => r.Out), batch.ImportedCount);
    }

    public static ImportDetection Detection(ImportBatch batch) =>
        batch.Detected is null ? throw new BusinessRuleException(ErrorCodes.InvalidImportState, "Lote ainda não analisado.") : JsonSerializer.Deserialize<ImportDetection>(batch.Detected, Json)!;

    public static ImportMapping? Mapping(ImportBatch batch) =>
        batch.Mapping is null ? null : JsonSerializer.Deserialize<ImportMapping>(batch.Mapping, Json);

    // ------------------------------------------------------------------ internals

    private async Task<ImportBatch> LoadAsync(Guid id, int expectedVersion, CancellationToken ct)
    {
        var batch = await db.ImportBatches.SingleOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException("Importação", "importId");
        if (batch.Version != expectedVersion)
        {
            throw new ConcurrencyConflictException(batch.Version);
        }

        return batch;
    }

    private static void RequireState(ImportBatch batch, ImportStatus status)
    {
        if (batch.Status != status)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidImportState, "Operação não permitida no estado atual do lote.", "importId");
        }
    }

    private async Task SaveProfileAsync(Guid accountId, ImportDetection detection, ImportMapping mapping, CancellationToken ct)
    {
        var signature = CsvParsing.HeaderSignature(detection.Header);
        var json = JsonSerializer.Serialize(mapping, Json);
        var existing = await db.ImportProfiles.SingleOrDefaultAsync(p => p.AccountId == accountId && p.HeaderSignature == signature, ct);
        if (existing is null)
        {
            db.ImportProfiles.Add(new ImportProfile { Id = Guid.CreateVersion7(), WorkspaceId = ctx.WorkspaceId, AccountId = accountId, HeaderSignature = signature, Mapping = json });
        }
        else
        {
            existing.Mapping = json;
        }
    }

    /// <summary>BR-014-31/32.</summary>
    private async Task ClassifyAsync(Guid accountId, List<ImportRow> rows, CancellationToken ct)
    {
        var valid = rows.Where(r => r.Date is not null).ToList();
        if (valid.Count == 0)
        {
            return;
        }

        var fingerprints = valid.Select(r => r.Fingerprint!).Distinct().ToList();
        var externalIds = valid.Where(r => r.ExternalId is not null).Select(r => r.ExternalId!).Distinct().ToList();
        var active = new[] { TransactionStatus.Settled, TransactionStatus.PartiallyReversed, TransactionStatus.Reversed };
        var existingFp = await db.Transactions.AsNoTracking()
            .Where(t => t.AccountId == accountId && t.Fingerprint != null && fingerprints.Contains(t.Fingerprint) && active.Contains(t.Status))
            .GroupBy(t => t.Fingerprint!)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var existingExt = (await db.Transactions.AsNoTracking()
            .Where(t => (t.AccountId == accountId || t.DestinationAccountId == accountId) && t.ExternalId != null && externalIds.Contains(t.ExternalId) && t.Status != TransactionStatus.Cancelled)
            .Select(t => t.ExternalId!)
            .ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

        var minDate = valid.Min(r => r.Date!.Value).AddDays(-2);
        var maxDate = valid.Max(r => r.Date!.Value).AddDays(2);
        var nearby = await db.Transactions.AsNoTracking()
            .Where(t => (t.AccountId == accountId || t.DestinationAccountId == accountId) && active.Contains(t.Status)
                        && t.SettlementDate >= minDate && t.SettlementDate <= maxDate)
            .ToListAsync(ct);
        var candidates = nearby.Select(t => (Tx: t, Effect: t.SignedEffectOn(accountId))).ToList();
        var paired = new HashSet<Guid>();
        var seenFp = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var r in valid)
        {
            var k = seenFp[r.Fingerprint!] = seenFp.GetValueOrDefault(r.Fingerprint!) + 1;
            r.MatchedTransactionId = null;
            if ((r.ExternalId is not null && existingExt.Contains(r.ExternalId)) || existingFp.GetValueOrDefault(r.Fingerprint!) >= k)
            {
                r.Classification = ImportRowClassification.Duplicate;
                r.Include = false;
                var exact = candidates.FirstOrDefault(c => !paired.Contains(c.Tx.Id) && c.Tx.Fingerprint == r.Fingerprint);
                if (exact.Tx is not null)
                {
                    paired.Add(exact.Tx.Id);
                    r.MatchedTransactionId = exact.Tx.Id;
                }

                continue;
            }

            var match = candidates.FirstOrDefault(c => !paired.Contains(c.Tx.Id) && c.Effect == r.Amount
                && Math.Abs(c.Tx.SettlementDate!.Value.DayNumber - r.Date!.Value.DayNumber) <= 2);
            if (match.Tx is not null)
            {
                paired.Add(match.Tx.Id);
                r.Classification = ImportRowClassification.PossibleDuplicate;
                r.MatchedTransactionId = match.Tx.Id;
                r.Include = false;
            }
            else
            {
                r.Classification = ImportRowClassification.New;
                r.Include = true;
            }
        }
    }

    /// <summary>BR-014-22: last category used for the same normalized description in this account, else "Outras …".</summary>
    private async Task SuggestCategoriesAsync(Guid accountId, List<ImportRow> rows, CancellationToken ct)
    {
        var history = await db.Transactions.AsNoTracking()
            .Where(t => t.AccountId == accountId && t.CategoryId != null && t.Status != TransactionStatus.Cancelled)
            .OrderByDescending(t => t.CreatedAt)
            .Take(5000)
            .Select(t => new { t.Description, t.CategoryId, t.Type })
            .ToListAsync(ct);
        var activeCats = await db.Categories.AsNoTracking().Where(c => c.Status == ResourceStatus.Active).ToListAsync(ct);
        var activeIds = activeCats.Select(c => c.Id).ToHashSet();
        var byDesc = new Dictionary<(string, TransactionType), Guid>();
        foreach (var h in history)
        {
            var key = (CsvParsing.NormalizeDescription(h.Description), h.Type);
            if (!byDesc.ContainsKey(key) && activeIds.Contains(h.CategoryId!.Value))
            {
                byDesc[key] = h.CategoryId.Value;
            }
        }

        var otherIncome = activeCats.FirstOrDefault(c => c.Kind == CategoryKind.Income && c.Name == DefaultCategories.OtherIncome)?.Id
            ?? activeCats.FirstOrDefault(c => c.Kind == CategoryKind.Income)?.Id;
        var otherExpense = activeCats.FirstOrDefault(c => c.Kind == CategoryKind.Expense && c.Name == DefaultCategories.OtherExpense)?.Id
            ?? activeCats.FirstOrDefault(c => c.Kind == CategoryKind.Expense)?.Id;
        foreach (var r in rows.Where(r => r.Amount is not null))
        {
            var type = r.Amount > 0 ? TransactionType.Income : TransactionType.Expense;
            r.CategoryId = byDesc.TryGetValue((CsvParsing.NormalizeDescription(r.Description!), type), out var c) ? c
                : type == TransactionType.Income ? otherIncome : otherExpense;
            if (r.CategoryId is null && r.Include)
            {
                r.Include = false;
                r.Error = "Nenhuma categoria ativa disponível.";
            }
        }
    }
}

/// <summary>Job handlers for the import pipeline.</summary>
public sealed class ImportJobHandler(string kind, ImportService imports) : IJobHandler
{
    public string Kind => kind;

    public Task HandleAsync(JsonElement payload, CancellationToken ct)
    {
        var id = payload.GetProperty("batchId").GetGuid();
        return kind switch
        {
            ImportService.ParseJob => imports.ParseAsync(id, ct),
            ImportService.ValidateJob => imports.ValidateAsync(id, ct),
            _ => imports.ExecuteConfirmAsync(id, ct),
        };
    }

    public Task OnFailedAsync(JsonElement payload, string error, CancellationToken ct) =>
        imports.MarkFailedAsync(payload.GetProperty("batchId").GetGuid(), error, ct);
}
