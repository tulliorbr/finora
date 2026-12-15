using Finora.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Finora.Infrastructure.Persistence;

/// <summary>SQL for row locks and atomic balance updates (BR-011-34, BR-011-61). Must run inside the command transaction.</summary>
internal sealed class LedgerStore(FinoraDbContext db) : ILedgerStore
{
    private static readonly TimeSpan IdempotencyRetention = TimeSpan.FromHours(24);

    public async Task<IReadOnlyList<LedgerTargetState>> LockTargetsAsync(Guid workspaceId, IReadOnlyCollection<Guid> ledgerAccountIds, CancellationToken ct)
    {
        var ids = ledgerAccountIds.ToArray();
        await Exec(() => db.Database.ExecuteSqlAsync($"select 1 from financial_accounts where workspace_id = {workspaceId} and ledger_account_id = any({ids}) order by id for update", ct));
        await Exec(() => db.Database.ExecuteSqlAsync($"select 1 from categories where workspace_id = {workspaceId} and ledger_account_id = any({ids}) order by id for update", ct));

        var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = (NpgsqlTransaction?)db.Database.CurrentTransaction?.GetDbTransaction();
        cmd.CommandText = """
            select l.id,
                   case when fa.id is not null then 0 when c.id is not null then 1 else 2 end,
                   coalesce(fa.id, c.id),
                   coalesce(fa.status, c.status, 'Active') = 'Active'
            from ledger_accounts l
            left join financial_accounts fa on fa.ledger_account_id = l.id
            left join categories c on c.ledger_account_id = l.id
            where l.workspace_id = @ws and l.id = any(@ids)
            """;
        cmd.Parameters.AddWithValue("ws", workspaceId);
        cmd.Parameters.AddWithValue("ids", ids);
        var result = new List<LedgerTargetState>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new LedgerTargetState(
                reader.GetGuid(0),
                (LedgerTargetKind)reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetGuid(2),
                reader.GetBoolean(3)));
        }

        return result;
    }

    public async Task LockEntitiesAsync(Guid workspaceId, IReadOnlyCollection<Guid> accountIds, IReadOnlyCollection<Guid> categoryIds, bool exclusive, CancellationToken ct)
    {
        var accounts = accountIds.ToArray();
        var categories = categoryIds.ToArray();
        if (accounts.Length > 0)
        {
            await Exec(() => exclusive
                ? db.Database.ExecuteSqlAsync($"select 1 from financial_accounts where workspace_id = {workspaceId} and id = any({accounts}) order by id for update", ct)
                : db.Database.ExecuteSqlAsync($"select 1 from financial_accounts where workspace_id = {workspaceId} and id = any({accounts}) order by id for share", ct));
        }

        if (categories.Length > 0)
        {
            await Exec(() => exclusive
                ? db.Database.ExecuteSqlAsync($"select 1 from categories where workspace_id = {workspaceId} and id = any({categories}) order by id for update", ct)
                : db.Database.ExecuteSqlAsync($"select 1 from categories where workspace_id = {workspaceId} and id = any({categories}) order by id for share", ct));
        }
    }

    public async Task ApplyBalanceDeltasAsync(Guid workspaceId, IReadOnlyDictionary<Guid, decimal> deltas, CancellationToken ct)
    {
        var ordered = deltas.OrderBy(d => d.Key).ToArray();
        var ids = ordered.Select(d => d.Key).ToArray();
        var amounts = ordered.Select(d => d.Value).ToArray();
        await Exec(() => db.Database.ExecuteSqlAsync($"select 1 from account_balances where workspace_id = {workspaceId} and ledger_account_id = any({ids}) order by ledger_account_id for update", ct));
        var updated = await Exec(() => db.Database.ExecuteSqlAsync($"""
            update account_balances b
            set balance = b.balance + d.delta, version = b.version + 1
            from unnest({ids}::uuid[], {amounts}::numeric[]) as d(id, delta)
            where b.ledger_account_id = d.id and b.workspace_id = {workspaceId}
            """, ct));
        if (updated != ids.Length)
        {
            throw new InvalidOperationException("LEDGER_INVARIANT_VIOLATION: missing balance rows.");
        }
    }

    public async Task<bool> TryInsertIdempotencyKeyAsync(Guid workspaceId, Guid key, string operation, string requestHash, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var expiredBefore = now - IdempotencyRetention;
        var rows = await Exec(() => db.Database.ExecuteSqlAsync($"""
            insert into idempotency_keys (workspace_id, key, operation, request_hash, created_by, created_at)
            values ({workspaceId}, {key}, {operation}, {requestHash}, {userId}, {now})
            on conflict (workspace_id, key) do update
              set operation = excluded.operation, request_hash = excluded.request_hash, result_id = null,
                  created_by = excluded.created_by, created_at = excluded.created_at
              where idempotency_keys.created_at < {expiredBefore}
            """, ct));
        return rows == 1;
    }

    public Task LockTransactionAsync(Guid workspaceId, Guid transactionId, CancellationToken ct) =>
        Exec(() => db.Database.ExecuteSqlAsync($"select 1 from transactions where workspace_id = {workspaceId} and id = {transactionId} for update", ct));

    private static async Task<T> Exec<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (PostgresException pg)
        {
            throw PostgresErrorTranslator.Translate(pg, pg);
        }
    }
}
