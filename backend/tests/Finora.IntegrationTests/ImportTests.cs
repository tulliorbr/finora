using System.Text;
using Finora.Application.Common;
using Finora.Application.Imports;
using Finora.Application.Transactions;
using Finora.Domain.Common;
using Finora.Domain.Transactions;
using Finora.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Finora.IntegrationTests;

public class ImportTests(PostgresFixture fixture) : IntegrationTest(fixture)
{
    private static readonly ImportMapping GenericBank = new()
    {
        DateColumn = 0,
        DateFormat = "dd/MM/yyyy",
        AmountColumn = 3,
        DecimalSeparator = ',',
        ThousandsSeparator = '.',
        DescriptionColumns = [1],
        HasHeader = true,
    };

    private static byte[] File(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "fixtures", "imports")))
        {
            dir = dir.Parent;
        }

        return System.IO.File.ReadAllBytes(Path.Combine(dir!.FullName, "fixtures", "imports", name));
    }

    private Task<ImportBatch> Batch(Guid id) => App.DbAsync(db => db.ImportBatches.IgnoreQueryFilters().AsNoTracking().SingleAsync(b => b.Id == id));

    private Task<List<ImportRow>> Rows(Guid id) => App.DbAsync(db => db.ImportRows.IgnoreQueryFilters().AsNoTracking().Where(r => r.BatchId == id).OrderBy(r => r.LineNumber).ToListAsync());

    private async Task<Guid> UploadAndPreview(Actor a, Guid account, byte[] file, ImportMapping mapping, string name = "extrato.csv")
    {
        var id = await a.Svc<ImportService, Guid>(s => s.UploadAsync(account, name, file, default));
        await App.DrainJobsAsync();
        var b = await Batch(id);
        if (b.Status == ImportStatus.Parsed)
        {
            await a.Svc<ImportService, ImportBatch>(s => s.SetMappingAsync(id, b.Version, mapping, saveProfile: true, default));
            await App.DrainJobsAsync();
        }

        Assert.Equal(ImportStatus.PreviewReady, (await Batch(id)).Status);
        return id;
    }

    private async Task Confirm(Actor a, Guid id, Guid? key = null)
    {
        var b = await Batch(id);
        await a.Svc<ImportService, CommandResult>(s => s.ConfirmAsync(id, key ?? Key(), b.Version, default));
        await App.DrainJobsAsync();
    }

    [Fact]
    [Trait("AC", "AC-014-01")]
    public async Task AC_014_01_Latin1_semicolon_file_is_detected_and_accents_preserved()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, "Corrente", 0m);
        var id = await ana.Svc<ImportService, Guid>(s => s.UploadAsync(acc, "extrato.csv", File("banco-generico-latin1.csv"), default));
        await App.DrainJobsAsync();
        var b = await Batch(id);
        Assert.Equal(ImportStatus.Parsed, b.Status);
        var d = ImportService.Detection(b);
        Assert.Equal("windows-1252", d.Encoding);
        Assert.Equal(';', d.Separator);
        Assert.True(d.HasHeader);
        Assert.Equal(["Data", "Histórico", "Documento", "Valor"], d.Header);
    }

    [Fact]
    [Trait("AC", "AC-014-02")]
    public async Task AC_014_02_Invalid_rows_carry_reasons_and_valid_rows_are_parsed()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, "Corrente", 0m);
        var id = await UploadAndPreview(ana, acc, File("banco-generico-latin1.csv"), GenericBank);
        var rows = await Rows(id);
        Assert.Equal(8, rows.Count);
        var invalid = rows.Where(r => r.Classification == ImportRowClassification.Invalid).ToList();
        Assert.Equal(2, invalid.Count);
        Assert.Contains(invalid, r => r.Error!.Contains("31/02/2026", StringComparison.Ordinal));
        Assert.Contains(invalid, r => r.Error!.Contains("zero", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(rows, r => r.Description == "Padaria São João" && r.Amount == -12.50m);
        Assert.Contains(rows, r => r.Description == "Aluguel; apartamento" && r.Amount == -2000m);
        Assert.Contains(rows, r => r.Amount == -1234.56m);
    }

    [Fact]
    [Trait("AC", "AC-014-03")]
    [Trait("AC", "AC-014-04")]
    [Trait("AC", "AC-014-11")]
    public async Task AC_014_03_04_11_Reimport_is_all_duplicates_and_balance_matches()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, "Corrente", 100m);
        var id = await UploadAndPreview(ana, acc, File("banco-generico-latin1.csv"), GenericBank);
        var rows = await Rows(id);
        Assert.Equal(2, rows.Count(r => r.Description == "Café Exemplo" && r.Classification == ImportRowClassification.New));
        await Confirm(ana, id);
        var done = await Batch(id);
        Assert.Equal(ImportStatus.Completed, done.Status);
        Assert.Equal(6, done.ImportedCount);
        Assert.Equal(100m + 5000m - 12.50m - 5m - 5m - 1234.56m - 2000m, await Balance(acc));
        var imported = await App.DbAsync(db => db.Transactions.IgnoreQueryFilters().Where(t => t.Origin == TransactionOrigin.Import).ToListAsync());
        Assert.All(imported, t => Assert.Equal(TransactionStatus.Settled, t.Status));
        Assert.Contains(imported, t => t.Type == TransactionType.Income && t.Amount == 5000m);

        // Second upload: profile is applied automatically (BR-014-11) and every row is DUPLICATE.
        var again = await ana.Svc<ImportService, Guid>(s => s.UploadAsync(acc, "extrato.csv", File("banco-generico-latin1.csv"), default));
        await App.DrainJobsAsync();
        Assert.Equal(ImportStatus.PreviewReady, (await Batch(again)).Status);
        var second = await Rows(again);
        Assert.All(second.Where(r => r.Classification != ImportRowClassification.Invalid), r => Assert.Equal(ImportRowClassification.Duplicate, r.Classification));
        Assert.DoesNotContain(second, r => r.Include);
        await Confirm(ana, again);
        Assert.Equal(0, (await Batch(again)).ImportedCount);
    }

    [Fact]
    [Trait("AC", "AC-014-05")]
    public async Task AC_014_05_Manual_transaction_two_days_apart_is_possible_duplicate()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, "Corrente", 1000m);
        await Expense(ana, acc, await CategoryId(ana, "Energia"), 120m, new DateOnly(2026, 12, 10));
        var id = await UploadAndPreview(ana, acc, File("debito-credito.csv"), new ImportMapping
        {
            DateColumn = 0,
            CreditColumn = 2,
            DebitColumn = 3,
            DescriptionColumns = [1],
            DecimalSeparator = ',',
            ThousandsSeparator = '.',
        });
        var rows = await Rows(id);
        var light = rows.Single(r => r.Amount == -120m);
        Assert.Equal(ImportRowClassification.PossibleDuplicate, light.Classification);
        Assert.False(light.Include);
        Assert.NotNull(light.MatchedTransactionId);
        Assert.Equal(ImportRowClassification.New, rows.Single(r => r.Amount == 150m).Classification);

        // Possible duplicate can be included manually; duplicates cannot.
        var b = await Batch(id);
        await ana.Svc<ImportService, ImportBatch>(s => s.UpdateRowsAsync(id, b.Version, [new ImportRowChange(light.Id, true, null)], default));
        await Confirm(ana, id);
        Assert.Equal(1000m - 120m + 150m - 120m, await Balance(acc));
    }

    [Fact]
    [Trait("AC", "AC-014-06")]
    public async Task AC_014_06_Repeated_confirmation_with_same_key_imports_once()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, "Cartão", 0m, Domain.Accounts.AccountType.CreditCard);
        var id = await UploadAndPreview(ana, acc, File("cartao-sinal-invertido.csv"), new ImportMapping
        {
            DateColumn = 0,
            DateFormat = "yyyy-MM-dd",
            AmountColumn = 2,
            DecimalSeparator = '.',
            ThousandsSeparator = null,
            DescriptionColumns = [1],
            ExternalIdColumn = 3,
            InvertSign = true,
        });
        var b = await Batch(id);
        var key = Key();
        await ana.Svc<ImportService, CommandResult>(s => s.ConfirmAsync(id, key, b.Version, default));
        var replay = await ana.Svc<ImportService, CommandResult>(s => s.ConfirmAsync(id, key, b.Version, default));
        Assert.True(replay.Replayed);
        await App.DrainJobsAsync();
        Assert.Equal(3, (await Batch(id)).ImportedCount);
        Assert.Equal(-89.90m - 39.90m + 20m, await Balance(acc));
        Assert.Equal(3, await App.DbAsync(db => db.Transactions.IgnoreQueryFilters().CountAsync(t => t.ExternalId != null)));
    }

    [Theory]
    [Trait("AC", "AC-014-07")]
    [InlineData(3)]
    [InlineData(ImportService.ConfirmChunkSize + 3)] // after a whole chunk was already written (same DB transaction)
    public async Task AC_014_07_Failure_midway_rolls_back_everything(int failAt)
    {
        var hook = new FailingHook { FailAt = failAt };
        var app = await TestApp.CreateAsync(Fixture, s => s.AddSingleton<IImportConfirmHook>(hook));
        try
        {
            var ana = await app.NewWorkspaceAsync();
            var acc = await CreateAccount(ana, "Corrente", 50m);
            var content = failAt < 10 ? File("banco-generico-latin1.csv") : SimulatedCsv(failAt + 10, out _);
            var id = await ana.Svc<ImportService, Guid>(s => s.UploadAsync(acc, "x.csv", content, default));
            await app.DrainJobsAsync();
            var b = await app.DbAsync(db => db.ImportBatches.IgnoreQueryFilters().SingleAsync(x => x.Id == id));
            await ana.Svc<ImportService, ImportBatch>(s => s.SetMappingAsync(id, b.Version, failAt < 10 ? GenericBank : SimulatedMapping, false, default));
            await app.DrainJobsAsync();
            b = await app.DbAsync(db => db.ImportBatches.IgnoreQueryFilters().SingleAsync(x => x.Id == id));
            await ana.Svc<ImportService, CommandResult>(s => s.ConfirmAsync(id, Key(), b.Version, default));
            for (var attempt = 0; attempt < 3; attempt++)
            {
                await app.DrainJobsAsync(); // transient failure → retried with backoff (max 3 attempts)
                app.Time.Advance(TimeSpan.FromMinutes(1));
            }

            b = await app.DbAsync(db => db.ImportBatches.IgnoreQueryFilters().SingleAsync(x => x.Id == id));
            Assert.Equal(ImportStatus.Failed, b.Status);
            Assert.Equal(0, await app.DbAsync(db => db.Transactions.IgnoreQueryFilters().CountAsync()));
            Assert.Equal(50m, await Balance(acc));
            Assert.Equal(3, await app.DbAsync(db => db.BackgroundJobs.Where(j => j.Kind == ImportService.ConfirmJob).Select(j => j.Attempts).SingleAsync()));
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    [Fact]
    [Trait("AC", "AC-014-10")]
    public async Task AC_014_10_Viewer_cannot_upload_and_other_workspace_cannot_see_batch()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, "Corrente", 0m);
        var viewer = await App.AddMemberAsync(ana, Domain.Workspaces.WorkspaceRole.Viewer);
        await Assert.ThrowsAsync<ForbiddenException>(() => viewer.Svc<ImportService, Guid>(s => s.UploadAsync(acc, "x.csv", File("debito-credito.csv"), default)));
        var id = await ana.Svc<ImportService, Guid>(s => s.UploadAsync(acc, "x.csv", File("debito-credito.csv"), default));
        var bia = await App.NewWorkspaceAsync("Bia");
        Assert.Null(await bia.Svc<ImportService, ImportBatch?>(s => s.FindAsync(id, default)));
    }

    [Fact]
    [Trait("AC", "AC-014-08")]
    public async Task AC_014_08_File_over_five_megabytes_is_rejected_without_batch()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, "Corrente", 0m);
        var big = Encoding.UTF8.GetBytes(new string('a', 6 * 1024 * 1024));
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => ana.Svc<ImportService, Guid>(s => s.UploadAsync(acc, "big.csv", big, default)));
        Assert.Equal(ErrorCodes.FileTooLarge, ex.Code);
        Assert.Equal(0, await App.DbAsync(db => db.ImportBatches.IgnoreQueryFilters().CountAsync()));
    }

    [Fact]
    [Trait("AC", "AC-014-09")]
    public async Task AC_014_09_Twenty_thousand_rows_preview_and_confirm_within_budget()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, "Corrente", 0m);
        var csv = SimulatedCsv(20_000, out _);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var id = await UploadAndPreview(ana, acc, csv, SimulatedMapping);
        var preview = sw.Elapsed;
        sw.Restart();
        await Confirm(ana, id);
        var confirm = sw.Elapsed;
        var final = await Batch(id);
        var jobErrors = await App.DbAsync(db => db.BackgroundJobs.Where(j => j.LastError != null).Select(j => j.LastError).ToListAsync());
        Assert.True(final.ImportedCount == 20_000, $"{final.Status} {final.Error} {string.Join(" | ", jobErrors)} preview={preview}");
        Assert.True(preview < TimeSpan.FromSeconds(30), $"preview {preview}");
        Assert.True(confirm < TimeSpan.FromSeconds(60), $"confirm {confirm}");
    }

    private static readonly ImportMapping SimulatedMapping = new() { DateColumn = 0, AmountColumn = 2, DescriptionColumns = [1] };

    /// <summary>SIMULATED statement with <paramref name="rows"/> distinct expenses in November 2026.</summary>
    private static byte[] SimulatedCsv(int rows, out int count)
    {
        var sb = new StringBuilder("Data;Descrição;Valor\n");
        for (var i = 0; i < rows; i++)
        {
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{1 + (i % 28):00}/11/2026;Compra simulada {i};-{1 + (i % 500)},{i % 100:00}\n");
        }

        count = rows;
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private sealed class FailingHook : IImportConfirmHook
    {
        public int FailAt { get; init; }

        public void BeforeRow(int index)
        {
            if (index == FailAt)
            {
                throw new InvalidOperationException("falha injetada");
            }
        }
    }
}
