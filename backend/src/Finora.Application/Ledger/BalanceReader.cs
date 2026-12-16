using Finora.Application.Abstractions;
using Finora.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Ledger;

/// <summary>
/// Balance at a date (BR-011-30: Σ postings with effectiveDate ≤ date), computed from the cheaper end of history.
/// <para>
/// Identity used: Σ(p ≤ d) = projection − Σ(p &gt; d), where the projection (<c>account_balances</c>) is maintained in the
/// same database transaction as the postings and is continuously reconciled (SPEC-011). For recent dates the suffix is
/// tiny, so dashboards and statements no longer scan years of postings (NFR-PERF-03/05). Projection and postings are
/// read in a single SQL statement, hence from the same snapshot. For older dates the plain prefix sum is cheaper.
/// </para>
/// </summary>
public sealed class BalanceReader(IFinoraDb db, RequestContext ctx, WorkspaceClock clock)
{
    /// <summary>Dates at or after this many days before today read the suffix.</summary>
    public const int SuffixWindowDays = 400;

    private bool UseSuffix(DateOnly date) => date >= clock.Today(ctx.Workspace.TimeZone).AddDays(-SuffixWindowDays);

    /// <summary>Balance per ledger account at <paramref name="date"/> (missing ledgers → 0).</summary>
    public async Task<Dictionary<Guid, decimal>> AtAsync(Guid[] ledgers, DateOnly date, CancellationToken ct)
    {
        if (ledgers.Length == 0)
        {
            return [];
        }

        var ws = ctx.WorkspaceId;
        var rows = UseSuffix(date)
            ? await db.Database.SqlQuery<LedgerTotal>($"""
                select l.id as ledger_account_id,
                       coalesce((select b.balance from account_balances b where b.workspace_id = {ws} and b.ledger_account_id = l.id), 0)
                     - coalesce((select sum(p.amount) from postings p
                                 where p.workspace_id = {ws} and p.ledger_account_id = l.id and p.effective_date > {date}), 0) as total
                from unnest({ledgers}) as l(id)
                """).ToListAsync(ct)
            : await db.Database.SqlQuery<LedgerTotal>($"""
                select p.ledger_account_id, sum(p.amount) as total
                from postings p
                where p.workspace_id = {ws} and p.ledger_account_id = any({ledgers}) and p.effective_date <= {date}
                group by p.ledger_account_id
                """).ToListAsync(ct);
        return rows.ToDictionary(r => r.LedgerAccountId, r => r.Total);
    }

    public async Task<decimal> AtAsync(Guid ledger, DateOnly date, CancellationToken ct) =>
        (await AtAsync([ledger], date, ct)).GetValueOrDefault(ledger);

    /// <summary>Combined balance of <paramref name="ledgers"/> at each cutoff date, in one round trip.</summary>
    public async Task<Dictionary<DateOnly, decimal>> TotalsAtAsync(Guid[] ledgers, IReadOnlyCollection<DateOnly> cutoffs, CancellationToken ct)
    {
        var result = cutoffs.Distinct().ToDictionary(c => c, _ => 0m);
        if (ledgers.Length == 0 || result.Count == 0)
        {
            return result;
        }

        var ws = ctx.WorkspaceId;
        var min = result.Keys.Min();
        var max = result.Keys.Max();
        if (UseSuffix(min))
        {
            // Row with null day = Σ projection; other rows = Σ postings per day after the earliest cutoff.
            var rows = await db.Database.SqlQuery<DayTotal>($"""
                select null::date as day, coalesce(sum(b.balance), 0) as total
                from account_balances b where b.workspace_id = {ws} and b.ledger_account_id = any({ledgers})
                union all
                select p.effective_date, sum(p.amount)
                from postings p
                where p.workspace_id = {ws} and p.ledger_account_id = any({ledgers}) and p.effective_date > {min}
                group by p.effective_date
                """).ToListAsync(ct);
            var current = rows.Where(r => r.Day is null).Sum(r => r.Total);
            foreach (var c in result.Keys.ToList())
            {
                result[c] = current - rows.Where(r => r.Day > c).Sum(r => r.Total);
            }
        }
        else
        {
            var rows = await db.Database.SqlQuery<DayTotal>($"""
                select p.effective_date as day, sum(p.amount) as total
                from postings p
                where p.workspace_id = {ws} and p.ledger_account_id = any({ledgers}) and p.effective_date <= {max}
                group by p.effective_date
                """).ToListAsync(ct);
            foreach (var c in result.Keys.ToList())
            {
                result[c] = rows.Where(r => r.Day <= c).Sum(r => r.Total);
            }
        }

        return result;
    }

    private sealed record LedgerTotal(Guid LedgerAccountId, decimal Total);

    private sealed record DayTotal(DateOnly? Day, decimal Total);
}
