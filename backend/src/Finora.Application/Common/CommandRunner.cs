using System.Data;
using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Domain.Audit;
using Finora.Domain.Common;
using Finora.Domain.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Finora.Application.Common;

/// <summary>Idempotency record (BR-011-50..54).</summary>
public sealed class IdempotencyRecord
{
    public Guid WorkspaceId { get; set; }

    public Guid Key { get; set; }

    public string Operation { get; set; } = string.Empty;

    public string RequestHash { get; set; } = string.Empty;

    public Guid? ResultId { get; set; }

    public Guid CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed record AuditEntry(string EntityType, Guid EntityId, object? Changes = null);

/// <summary>Outcome of a command. <see cref="Replayed"/> is true when an idempotent replay returned a previous result.</summary>
public sealed record CommandResult(Guid Id, bool Replayed);

public static class FinoraMetrics
{
    public const string MeterName = "Finora";

    /// <summary>Spans of background jobs (NFR-OBS-02).</summary>
    public const string JobsSourceName = "Finora.Jobs";

    public static readonly System.Diagnostics.ActivitySource Jobs = new(JobsSourceName);

    private static readonly Meter Meter = new(MeterName);

    public static readonly Counter<long> EntriesPosted = Meter.CreateCounter<long>("finora.ledger.entries.posted");
    public static readonly Counter<long> IdempotencyReplays = Meter.CreateCounter<long>("finora.idempotency.replays");
    public static readonly Counter<long> ConcurrencyConflicts = Meter.CreateCounter<long>("finora.concurrency.conflicts");
    public static readonly Counter<long> ImportRows = Meter.CreateCounter<long>("finora.imports.rows");
    public static readonly Histogram<double> JobDuration = Meter.CreateHistogram<double>("finora.jobs.duration", "ms");
    private static long _divergences;

    static FinoraMetrics()
    {
        Meter.CreateObservableGauge("finora.ledger.reconciliation.divergences", () => Interlocked.Read(ref _divergences));
    }

    public static void SetDivergences(long value) => Interlocked.Exchange(ref _divergences, value);
}

/// <summary>
/// Runs a write use case in one database transaction with idempotency, audit and transient retries
/// (BR-011-52/53/62/63, BR-011-70, BR-010-40).
/// </summary>
public sealed class CommandRunner(IFinoraDb db, ILedgerStore store, RequestContext ctx, WorkspaceClock clock, ILogger<CommandRunner> logger)
{
    private const int MaxAttempts = 3;
    private static readonly JsonSerializerOptions HashJson = new() { WriteIndented = false };

    public OperationContext OperationContext() =>
        new(ctx.UserId, clock.Today(ctx.Workspace.TimeZone), clock.Now);

    /// <summary>Records a read-side audited operation (e.g., exports — BR-015-24).</summary>
    public async Task AuditOnlyAsync(string operation, CancellationToken ct)
    {
        db.AuditEvents.Add(AuditEvent.Create(ctx.WorkspaceId, ctx.UserId, operation, "Workspace", ctx.WorkspaceId, null, ctx.CorrelationId, clock.Now));
        await db.SaveChangesAsync(ct);
    }

    public async Task<CommandResult> RunAsync(
        string operation,
        Guid? idempotencyKey,
        object input,
        Func<OperationContext, CancellationToken, Task<(Guid Id, AuditEntry Audit)>> body,
        CancellationToken ct)
    {
        var requestHash = idempotencyKey is null ? string.Empty : Hash(operation, input);
        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                var op = OperationContext();
                if (idempotencyKey is { } key)
                {
                    var inserted = await store.TryInsertIdempotencyKeyAsync(ctx.WorkspaceId, key, operation, requestHash, op.UserId, op.Now, ct);
                    if (!inserted)
                    {
                        await tx.RollbackAsync(ct);
                        return await ReplayAsync(key, operation, requestHash, ct);
                    }
                }

                var (id, audit) = await body(op, ct);
                if (idempotencyKey is { } k)
                {
                    await db.IdempotencyKeys
                        .Where(r => r.WorkspaceId == ctx.WorkspaceId && r.Key == k)
                        .ExecuteUpdateAsync(s => s.SetProperty(r => r.ResultId, id), ct);
                }

                db.AuditEvents.Add(AuditEvent.Create(
                    ctx.WorkspaceId,
                    op.UserId,
                    operation,
                    audit.EntityType,
                    audit.EntityId,
                    audit.Changes is null ? null : JsonSerializer.Serialize(audit.Changes),
                    ctx.CorrelationId,
                    op.Now));

                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return new CommandResult(id, false);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await tx.RollbackAsync(CancellationToken.None);
                FinoraMetrics.ConcurrencyConflicts.Add(1);
                var current = -1;
                var entry = ex.Entries.Count > 0 ? ex.Entries[0] : null;
                if (entry is not null)
                {
                    var values = await entry.GetDatabaseValuesAsync(CancellationToken.None);
                    if (values?["Version"] is int v)
                    {
                        current = v;
                    }
                }

                throw new ConcurrencyConflictException(current);
            }
            catch (TransientDbException ex) when (attempt < MaxAttempts)
            {
                await tx.RollbackAsync(CancellationToken.None);
                logger.LogWarning(ex, "Transient database failure on {Operation}, attempt {Attempt}", operation, attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(25 * attempt * attempt), ct);
            }
            catch (ConcurrencyConflictException)
            {
                FinoraMetrics.ConcurrencyConflicts.Add(1);
                throw;
            }
        }
    }

    private async Task<CommandResult> ReplayAsync(Guid key, string operation, string requestHash, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var record = await db.IdempotencyKeys.AsNoTracking()
            .SingleAsync(r => r.WorkspaceId == ctx.WorkspaceId && r.Key == key, ct);
        if (record.Operation != operation || record.RequestHash != requestHash || record.ResultId is null)
        {
            throw new IdempotencyKeyReusedException();
        }

        FinoraMetrics.IdempotencyReplays.Add(1, new KeyValuePair<string, object?>("operation", operation));
        return new CommandResult(record.ResultId.Value, true);
    }

    private static string Hash(string operation, object input)
    {
        var json = JsonSerializer.Serialize(input, input.GetType(), HashJson);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(operation + "\n" + json)));
    }
}
