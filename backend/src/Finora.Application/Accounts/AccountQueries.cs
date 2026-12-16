using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Domain.Accounts;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Accounts;

public enum AccountOrderField
{
    Name,
    Type,
    CreatedAt,
    CurrentBalance,
}

public sealed record AccountFilter(IReadOnlyList<ResourceStatus>? Statuses = null, IReadOnlyList<AccountType>? Types = null, string? Search = null);

public enum CounterpartKind
{
    FinancialAccount,
    Category,
    OpeningBalance,
}

public sealed record StatementLine(
    Guid PostingId,
    Guid JournalEntryId,
    JournalEntryType EntryType,
    DateOnly EffectiveDate,
    decimal Amount,
    decimal RunningBalance,
    Guid? TransactionId,
    string Description,
    CounterpartKind CounterpartKind,
    Guid? CounterpartId,
    string CounterpartName);

public sealed record StatementSummary(decimal OpeningBalance, decimal Inflows, decimal Outflows, decimal ClosingBalance);

public sealed record Statement(StatementSummary Summary, Page<StatementLine> Lines, IReadOnlyList<Transaction> Planned);

/// <summary>Read side of SPEC-007: lists, balances and statements (BR-007-11, BR-007-20..24).</summary>
public sealed class AccountQueries(IFinoraDb db, RequestContext ctx, WorkspaceClock clock)
{
    /// <summary>Statement period limit (BR-007-20).</summary>
    public const int MaxStatementYears = 5;

    public async Task<Page<FinancialAccount>> ListAsync(AccountFilter filter, AccountOrderField order, bool descending, PageRequest page, CancellationToken ct)
    {
        var statuses = filter.Statuses is { Count: > 0 } s ? s : [ResourceStatus.Active];
        var q = db.FinancialAccounts.AsNoTracking().Where(a => statuses.Contains(a.Status));
        if (filter.Types is { Count: > 0 } types)
        {
            q = q.Where(a => types.Contains(a.Type));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var key = NameKey.From(filter.Search);
            q = q.Where(a => a.NameKey.Contains(key));
        }

        var all = await q.ToListAsync(ct);
        var balances = await CurrentBalancesAsync(all.Select(a => a.LedgerAccountId).ToArray(), ct);
        IEnumerable<FinancialAccount> sorted = order switch
        {
            AccountOrderField.Type => all.OrderBy(a => a.Type).ThenBy(a => a.NameKey, StringComparer.Ordinal),
            AccountOrderField.CreatedAt => all.OrderBy(a => a.CreatedAt),
            AccountOrderField.CurrentBalance => all.OrderBy(a => balances.GetValueOrDefault(a.LedgerAccountId)).ThenBy(a => a.NameKey, StringComparer.Ordinal),
            _ => all.OrderBy(a => a.NameKey, StringComparer.Ordinal),
        };
        if (descending)
        {
            sorted = sorted.Reverse();
        }

        return OffsetCursor.Slice(sorted.ToList(), page);
    }

    public Task<FinancialAccount?> FindAsync(Guid id, CancellationToken ct) =>
        db.FinancialAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct);

    /// <summary>Current balances from the projection (BR-011-34), batched for DataLoaders.</summary>
    public async Task<IReadOnlyDictionary<Guid, decimal>> CurrentBalancesAsync(IReadOnlyCollection<Guid> ledgerIds, CancellationToken ct) =>
        await db.AccountBalances.AsNoTracking()
            .Where(b => ledgerIds.Contains(b.LedgerAccountId))
            .ToDictionaryAsync(b => b.LedgerAccountId, b => b.Balance, ct);

    /// <summary>BR-011-30: Σ postings with effectiveDate ≤ date.</summary>
    public async Task<decimal> BalanceAtAsync(Guid ledgerId, DateOnly date, CancellationToken ct) =>
        await db.Postings.Where(p => p.LedgerAccountId == ledgerId && p.EffectiveDate <= date).SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

    /// <summary>BR-011-32: current balance + planned effects with dueDate ≤ date (overdue included).</summary>
    public async Task<decimal> ProjectedBalanceAsync(FinancialAccount account, DateOnly date, CancellationToken ct)
    {
        var current = (await CurrentBalancesAsync([account.LedgerAccountId], ct)).GetValueOrDefault(account.LedgerAccountId);
        var planned = await db.Transactions.AsNoTracking()
            .Where(t => t.Status == TransactionStatus.Planned && t.DueDate <= date && (t.AccountId == account.Id || t.DestinationAccountId == account.Id))
            .ToListAsync(ct);
        return current + planned.Sum(t => t.SignedEffectOn(account.Id));
    }

    public async Task<Statement> StatementAsync(FinancialAccount account, DateOnly from, DateOnly to, bool includePlanned, PageRequest page, CancellationToken ct)
    {
        if (from > to)
        {
            throw new ValidationException(ErrorCodes.InvalidPeriod, "Data inicial posterior à final.", "from");
        }

        if (to > from.AddYears(MaxStatementYears))
        {
            throw new ValidationException(ErrorCodes.PeriodTooLong, $"Período máximo de {MaxStatementYears} anos.", "to");
        }

        var ws = ctx.WorkspaceId;
        var ledger = account.LedgerAccountId;
        var opening = await BalanceAtAsync(ledger, from.AddDays(-1), ct);
        var totals = await db.Postings.Where(p => p.LedgerAccountId == ledger && p.EffectiveDate >= from && p.EffectiveDate <= to)
            .GroupBy(_ => 1)
            .Select(g => new { In = g.Where(p => p.Amount > 0).Sum(p => (decimal?)p.Amount) ?? 0m, Out = g.Where(p => p.Amount < 0).Sum(p => (decimal?)-p.Amount) ?? 0m })
            .SingleOrDefaultAsync(ct);
        var inflows = totals?.In ?? 0m;
        var outflows = totals?.Out ?? 0m;
        var summary = new StatementSummary(opening, inflows, outflows, opening + inflows - outflows);

        var size = page.Size;
        var offset = page.Backward ? 0 : OffsetCursor.Decode(page.After) + 1;
        var rows = await db.Database.SqlQuery<StatementRow>($"""
            with lines as (
              select p.id as posting_id, e.id as journal_entry_id, e.type as entry_type, p.effective_date, p.amount,
                     e.transaction_id, e.created_at,
                     sum(p.amount) over (order by p.effective_date, e.created_at, p.id) as cumulative,
                     row_number() over (order by p.effective_date, e.created_at, p.id) as rn
              from postings p join journal_entries e on e.id = p.journal_entry_id
              where p.workspace_id = {ws} and p.ledger_account_id = {ledger}
                and p.effective_date between {from} and {to}
            )
            select l.posting_id, l.journal_entry_id, l.entry_type, l.effective_date, l.amount,
                   {opening} + l.cumulative as running_balance, l.transaction_id, l.rn,
                   coalesce(t.description, 'Saldo inicial') as description,
                   case when fa.id is not null then 0 when c.id is not null then 1 else 2 end as counterpart_kind,
                   coalesce(fa.id, c.id) as counterpart_id,
                   coalesce(fa.name, c.name, 'Saldo inicial') as counterpart_name
            from lines l
            left join transactions t on t.id = l.transaction_id
            left join lateral (select p2.ledger_account_id from postings p2
                               where p2.workspace_id = {ws} and p2.journal_entry_id = l.journal_entry_id and p2.id <> l.posting_id limit 1) o on true
            left join financial_accounts fa on fa.ledger_account_id = o.ledger_account_id
            left join categories c on c.ledger_account_id = o.ledger_account_id
            where l.rn > {offset}
            order by l.rn
            limit {size + 1}
            """).ToListAsync(ct);

        var items = rows.Take(size).Select(r => new PageItem<StatementLine>(
            new StatementLine(r.PostingId, r.JournalEntryId, Enum.Parse<JournalEntryType>(r.EntryType), r.EffectiveDate, r.Amount, r.RunningBalance, r.TransactionId, r.Description, (CounterpartKind)r.CounterpartKind, r.CounterpartId, r.CounterpartName),
            OffsetCursor.Encode((int)r.Rn - 1))).ToList();
        var lines = new Page<StatementLine>(items, rows.Count > size, offset > 0);

        IReadOnlyList<Transaction> planned = [];
        if (includePlanned)
        {
            planned = await db.Transactions.AsNoTracking()
                .Where(t => t.Status == TransactionStatus.Planned && t.DueDate >= from && t.DueDate <= to && (t.AccountId == account.Id || t.DestinationAccountId == account.Id))
                .OrderBy(t => t.DueDate)
                .ToListAsync(ct);
        }

        return new Statement(summary, lines, planned);
    }

    public DateOnly Today() => clock.Today(ctx.Workspace.TimeZone);

    private sealed record StatementRow(
        Guid PostingId,
        Guid JournalEntryId,
        string EntryType,
        DateOnly EffectiveDate,
        decimal Amount,
        decimal RunningBalance,
        Guid? TransactionId,
        long Rn,
        string Description,
        int CounterpartKind,
        Guid? CounterpartId,
        string CounterpartName);
}
