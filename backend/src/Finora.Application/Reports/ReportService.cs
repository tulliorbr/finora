using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Domain.Accounts;
using Finora.Domain.Categories;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Reports;

public enum ReportRegime
{
    Cash,
    Competence,
}

public enum Granularity
{
    Day,
    Week,
    Month,
}

public enum CategoryLevel
{
    Root,
    Leaf,
}

public sealed record ReportFilter(DateOnly From, DateOnly To, ReportRegime Regime = ReportRegime.Cash, IReadOnlyList<Guid>? AccountIds = null, IReadOnlyList<Guid>? CategoryIds = null);

public sealed record ResultTotals(decimal Income, decimal Expenses)
{
    /// <summary>RPT-05 = RPT-03 − RPT-04.</summary>
    public decimal Result => Income - Expenses;
}

public sealed record MonthPoint(int Year, int Month, bool Partial, decimal Income, decimal Expenses, decimal Result, decimal ClosingBalance);

public sealed record CategoryShare(Guid CategoryId, string Name, Guid? ParentId, CategoryKind Kind, decimal Amount, decimal? Percentage);

public sealed record CategoryDistribution(IReadOnlyList<CategoryShare> Income, IReadOnlyList<CategoryShare> Expenses, IReadOnlyList<CategoryShare> NonPositive);

public sealed record FinancialReport(ReportFilter Filter, string Currency, DateTimeOffset GeneratedAt, ResultTotals Totals, IReadOnlyList<MonthPoint> Monthly, CategoryDistribution ByCategory);

public sealed record CashFlowBucket(DateOnly Start, DateOnly End, decimal OpeningBalance, decimal Inflows, decimal Outflows, decimal ClosingBalance, decimal ProjectedInflows, decimal ProjectedOutflows, decimal ProjectedClosingBalance, bool IsProjected);

public sealed record CashFlowReport(DateOnly From, DateOnly To, Granularity Granularity, string Currency, DateTimeOffset GeneratedAt, IReadOnlyList<CashFlowBucket> Buckets);

public sealed record MetricComparison(decimal A, decimal B)
{
    /// <summary>RPT-10: Δ = B − A.</summary>
    public decimal Delta => B - A;

    /// <summary>RPT-10: Δ% = Δ / |A| × 100, null when A = 0. Rounded half-even to 2 places (presentation, BR-011-12).</summary>
    public decimal? DeltaPercent => A == 0m ? null : decimal.Round(Delta / Math.Abs(A) * 100m, 2, MidpointRounding.ToEven);
}

public sealed record CategoryComparison(Guid CategoryId, string Name, CategoryKind Kind, MetricComparison Values);

public sealed record PeriodComparison(MetricComparison Income, MetricComparison Expenses, MetricComparison Result, IReadOnlyList<CategoryComparison> ByCategory);

public sealed record OpenItems(int PayableCount, decimal PayableTotal, int OverduePayableCount, decimal OverduePayableTotal, int ReceivableCount, decimal ReceivableTotal, int OverdueReceivableCount, decimal OverdueReceivableTotal);

public sealed record AccountBalanceLine(Guid AccountId, string Name, AccountType Type, decimal Balance);

public sealed record ConsolidatedBalance(decimal Total, decimal Assets, decimal Liabilities, IReadOnlyList<AccountBalanceLine> Accounts);

public sealed record DashboardSummary(
    DateOnly Today,
    DateOnly MonthStart,
    DateOnly MonthEnd,
    string Currency,
    ConsolidatedBalance Balance,
    decimal ProjectedMonthEndBalance,
    ResultTotals Month,
    OpenItems OpenUntilMonthEnd,
    IReadOnlyList<CategoryShare> TopExpenseCategories,
    IReadOnlyList<MonthPoint> LastSixMonths);

/// <summary>Indicators of SPEC-015 (RPT-01..12). All computed server-side (BR-015-01).</summary>
public sealed class ReportService(IFinoraDb db, RequestContext ctx, WorkspaceClock clock)
{
    public const int MaxYears = 5;

    // ------------------------------------------------------------------ RPT-01 / RPT-02

    public async Task<ConsolidatedBalance> ConsolidatedAsync(DateOnly date, IReadOnlyList<Guid>? accountIds, CancellationToken ct)
    {
        var accounts = await AccountsAsync(accountIds, ct);
        var ledgerIds = accounts.Select(a => a.LedgerAccountId).ToArray();
        var sums = await db.Postings.Where(p => ledgerIds.Contains(p.LedgerAccountId) && p.EffectiveDate <= date)
            .GroupBy(p => p.LedgerAccountId)
            .Select(g => new { g.Key, Total = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Total, ct);
        var lines = accounts
            .Where(a => a.IsActive || sums.GetValueOrDefault(a.LedgerAccountId) != 0m)
            .Select(a => new AccountBalanceLine(a.Id, a.Name, a.Type, sums.GetValueOrDefault(a.LedgerAccountId)))
            .OrderBy(l => l.Name, StringComparer.CurrentCulture)
            .ToList();
        var assets = lines.Where(l => l.Type != AccountType.CreditCard).Sum(l => l.Balance);
        var liabilities = lines.Where(l => l.Type == AccountType.CreditCard).Sum(l => l.Balance);
        return new ConsolidatedBalance(assets + liabilities, assets, liabilities, lines);
    }

    // ------------------------------------------------------------------ RPT-03..07

    public async Task<FinancialReport> FinancialReportAsync(ReportFilter filter, CategoryLevel level, CancellationToken ct)
    {
        Validate(filter.From, filter.To);
        var scope = await ScopeAsync(filter.AccountIds, filter.CategoryIds, ct);
        var byLedger = await IncomeExpenseByLedgerAsync(filter.From, filter.To, filter.Regime, scope, ct);
        var totals = Totals(byLedger, scope);
        var monthly = await MonthlyAsync(filter, scope, ct);
        var distribution = Distribution(byLedger, scope, level);
        return new FinancialReport(filter, ctx.Workspace.Currency, clock.Now, totals, monthly, distribution);
    }

    public async Task<ResultTotals> ResultAsync(ReportFilter filter, CancellationToken ct)
    {
        Validate(filter.From, filter.To);
        var scope = await ScopeAsync(filter.AccountIds, filter.CategoryIds, ct);
        return Totals(await IncomeExpenseByLedgerAsync(filter.From, filter.To, filter.Regime, scope, ct), scope);
    }

    // ------------------------------------------------------------------ RPT-08 / RPT-09

    public async Task<CashFlowReport> CashFlowAsync(DateOnly from, DateOnly to, Granularity granularity, IReadOnlyList<Guid>? accountIds, bool includeProjection, CancellationToken ct)
    {
        Validate(from, to);
        var limit = granularity switch
        {
            Granularity.Day => from.AddDays(91),
            Granularity.Week => from.AddYears(2),
            _ => from.AddYears(MaxYears),
        };
        if (to > limit)
        {
            throw new ValidationException(ErrorCodes.GranularityNotAllowed, "Granularidade não permitida para este período.", "granularity");
        }

        var scope = await ScopeAsync(accountIds, null, ct);
        var faLedgers = scope.AccountLedgers;
        var ws = ctx.WorkspaceId;
        var flows = await db.Database.SqlQuery<DayFlow>($"""
            select p.effective_date as day,
                   coalesce(sum(p.amount) filter (where p.amount > 0), 0) as inflow,
                   coalesce(sum(-p.amount) filter (where p.amount < 0), 0) as outflow
            from postings p
            where p.workspace_id = {ws} and p.ledger_account_id = any({faLedgers})
              and p.effective_date between {from} and {to}
              and not exists (select 1 from postings p2
                              where p2.workspace_id = p.workspace_id and p2.journal_entry_id = p.journal_entry_id and p2.id <> p.id
                                and p2.ledger_account_id = any({faLedgers}))
            group by p.effective_date
            """).ToListAsync(ct);
        var opening = await db.Postings.Where(p => faLedgers.Contains(p.LedgerAccountId) && p.EffectiveDate < from).SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        var today = clock.Today(ctx.Workspace.TimeZone);
        var planned = includeProjection ? await PlannedInScopeAsync(scope, to, ct) : [];
        var buckets = new List<CashFlowBucket>();
        var running = opening;
        var projectedRunning = opening;
        foreach (var (start, end) in Buckets(from, to, granularity))
        {
            var inflow = flows.Where(f => f.Day >= start && f.Day <= end).Sum(f => f.Inflow);
            var outflow = flows.Where(f => f.Day >= start && f.Day <= end).Sum(f => f.Outflow);
            var bucketOpening = running;
            running += inflow - outflow;

            decimal pIn = 0, pOut = 0;
            if (includeProjection && end >= today)
            {
                foreach (var t in planned)
                {
                    // Overdue planned transactions are projected into the bucket containing today (RPT-09).
                    var date = t.DueDate!.Value < today ? today : t.DueDate.Value;
                    if (date < start || date > end)
                    {
                        continue;
                    }

                    var effect = ScopeEffect(t, scope);
                    if (effect > 0)
                    {
                        pIn += effect;
                    }
                    else
                    {
                        pOut -= effect;
                    }
                }
            }

            projectedRunning += inflow - outflow + pIn - pOut;
            buckets.Add(new CashFlowBucket(start, end, bucketOpening, inflow, outflow, running, pIn, pOut, projectedRunning, end > today));
        }

        return new CashFlowReport(from, to, granularity, ctx.Workspace.Currency, clock.Now, buckets);
    }

    // ------------------------------------------------------------------ RPT-10

    public async Task<PeriodComparison> CompareAsync(DateOnly aFrom, DateOnly aTo, DateOnly bFrom, DateOnly bTo, ReportRegime regime, IReadOnlyList<Guid>? accountIds, IReadOnlyList<Guid>? categoryIds, CancellationToken ct)
    {
        Validate(aFrom, aTo);
        Validate(bFrom, bTo);
        var scope = await ScopeAsync(accountIds, categoryIds, ct);
        var a = await IncomeExpenseByLedgerAsync(aFrom, aTo, regime, scope, ct);
        var b = await IncomeExpenseByLedgerAsync(bFrom, bTo, regime, scope, ct);
        var ta = Totals(a, scope);
        var tb = Totals(b, scope);
        var da = Distribution(a, scope, CategoryLevel.Root);
        var dbb = Distribution(b, scope, CategoryLevel.Root);
        var all = da.Income.Concat(da.Expenses).Concat(da.NonPositive).Concat(dbb.Income).Concat(dbb.Expenses).Concat(dbb.NonPositive)
            .GroupBy(c => c.CategoryId)
            .Select(g =>
            {
                var first = g.First();
                var va = da.Income.Concat(da.Expenses).Concat(da.NonPositive).FirstOrDefault(x => x.CategoryId == g.Key)?.Amount ?? 0m;
                var vb = dbb.Income.Concat(dbb.Expenses).Concat(dbb.NonPositive).FirstOrDefault(x => x.CategoryId == g.Key)?.Amount ?? 0m;
                return new CategoryComparison(g.Key, first.Name, first.Kind, new MetricComparison(va, vb));
            })
            .OrderBy(c => c.Kind).ThenByDescending(c => c.Values.B)
            .ToList();
        return new PeriodComparison(new MetricComparison(ta.Income, tb.Income), new MetricComparison(ta.Expenses, tb.Expenses), new MetricComparison(ta.Result, tb.Result), all);
    }

    // ------------------------------------------------------------------ RPT-11 / RPT-12 / dashboard

    public async Task<OpenItems> OpenItemsAsync(DateOnly until, IReadOnlyList<Guid>? accountIds, CancellationToken ct)
    {
        var today = clock.Today(ctx.Workspace.TimeZone);
        var q = db.Transactions.AsNoTracking().Where(t => t.Status == TransactionStatus.Planned && t.DueDate <= until && t.Type != TransactionType.Transfer);
        if (accountIds is { Count: > 0 } ids)
        {
            q = q.Where(t => ids.Contains(t.AccountId));
        }

        var items = await q.Select(t => new { t.Type, t.Amount, t.DueDate }).ToListAsync(ct);
        var pay = items.Where(i => i.Type == TransactionType.Expense).ToList();
        var rec = items.Where(i => i.Type == TransactionType.Income).ToList();
        return new OpenItems(
            pay.Count, pay.Sum(i => i.Amount), pay.Count(i => i.DueDate < today), pay.Where(i => i.DueDate < today).Sum(i => i.Amount),
            rec.Count, rec.Sum(i => i.Amount), rec.Count(i => i.DueDate < today), rec.Where(i => i.DueDate < today).Sum(i => i.Amount));
    }

    public async Task<decimal> ProjectedBalanceAsync(DateOnly until, IReadOnlyList<Guid>? accountIds, CancellationToken ct)
    {
        var today = clock.Today(ctx.Workspace.TimeZone);
        var scope = await ScopeAsync(accountIds, null, ct);
        var current = (await ConsolidatedAsync(today, accountIds, ct)).Total;
        var planned = await PlannedInScopeAsync(scope, until, ct);
        return current + planned.Sum(t => ScopeEffect(t, scope));
    }

    public async Task<DashboardSummary> DashboardAsync(IReadOnlyList<Guid>? accountIds, CancellationToken ct)
    {
        var today = clock.Today(ctx.Workspace.TimeZone);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var balance = await ConsolidatedAsync(today, accountIds, ct);
        var projected = await ProjectedBalanceAsync(monthEnd, accountIds, ct);
        var report = await FinancialReportAsync(new ReportFilter(monthStart, monthEnd, ReportRegime.Cash, accountIds), CategoryLevel.Root, ct);
        var open = await OpenItemsAsync(monthEnd, accountIds, ct);
        var sixStart = monthStart.AddMonths(-5);
        var scope = await ScopeAsync(accountIds, null, ct);
        var six = await MonthlyAsync(new ReportFilter(sixStart, monthEnd, ReportRegime.Cash, accountIds), scope, ct);
        return new DashboardSummary(today, monthStart, monthEnd, ctx.Workspace.Currency, balance, projected, report.Totals, open, report.ByCategory.Expenses.Take(5).ToList(), six);
    }

    // ------------------------------------------------------------------ internals

    private sealed record Scope(Guid[] AccountLedgers, Dictionary<Guid, Guid> AccountByLedger, HashSet<Guid> AccountIds, bool AllAccounts, Guid[] CategoryLedgers, Dictionary<Guid, Category> CategoryByLedger, bool AllCategories);

    private sealed record LedgerAmount(Guid LedgerAccountId, string Kind, decimal Total);

    private sealed record MonthRow(DateOnly Month, Guid LedgerAccountId, string Kind, decimal Total);

    private sealed record DayFlow(DateOnly Day, decimal Inflow, decimal Outflow);

    private static void Validate(DateOnly from, DateOnly to)
    {
        if (from > to)
        {
            throw new ValidationException(ErrorCodes.InvalidPeriod, "Data inicial posterior à final.", "from");
        }

        if (to > from.AddYears(MaxYears))
        {
            throw new ValidationException(ErrorCodes.PeriodTooLong, $"Período máximo de {MaxYears} anos.", "to");
        }
    }

    private async Task<List<FinancialAccount>> AccountsAsync(IReadOnlyList<Guid>? ids, CancellationToken ct)
    {
        var q = db.FinancialAccounts.AsNoTracking();
        if (ids is { Count: > 0 })
        {
            q = q.Where(a => ids.Contains(a.Id));
        }

        return await q.ToListAsync(ct);
    }

    private async Task<Scope> ScopeAsync(IReadOnlyList<Guid>? accountIds, IReadOnlyList<Guid>? categoryIds, CancellationToken ct)
    {
        var accounts = await AccountsAsync(accountIds, ct);
        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        IEnumerable<Category> selected = categories;
        if (categoryIds is { Count: > 0 })
        {
            var set = categoryIds.ToHashSet();
            selected = categories.Where(c => set.Contains(c.Id) || (c.ParentId is { } p && set.Contains(p)));
        }

        var sel = selected.ToList();
        return new Scope(
            accounts.Select(a => a.LedgerAccountId).ToArray(),
            accounts.ToDictionary(a => a.LedgerAccountId, a => a.Id),
            accounts.Select(a => a.Id).ToHashSet(),
            accountIds is not { Count: > 0 },
            sel.Select(c => c.LedgerAccountId).ToArray(),
            categories.ToDictionary(c => c.LedgerAccountId),
            categoryIds is not { Count: > 0 });
    }

    /// <summary>Σ postings on Income/Expense ledgers in the period for entries touching the account filter (RelA).</summary>
    private async Task<List<LedgerAmount>> IncomeExpenseByLedgerAsync(DateOnly from, DateOnly to, ReportRegime regime, Scope scope, CancellationToken ct)
    {
        var dateColumn = regime == ReportRegime.Cash ? "effective_date" : "competence_date"; // whitelisted, never user input
        var sql = $$"""
            select p.ledger_account_id, l.kind, sum(p.amount) as total
            from postings p
            join ledger_accounts l on l.id = p.ledger_account_id
            where p.workspace_id = {0} and p.{{dateColumn}} between {1} and {2}
              and l.kind in ('Income', 'Expense')
              and p.ledger_account_id = any({3})
              and ({4} or exists (select 1 from postings pa where pa.workspace_id = p.workspace_id and pa.journal_entry_id = p.journal_entry_id and pa.ledger_account_id = any({5})))
            group by p.ledger_account_id, l.kind
            """;
        return await db.Database.SqlQueryRaw<LedgerAmount>(sql, ctx.WorkspaceId, from, to, scope.CategoryLedgers, scope.AllAccounts, scope.AccountLedgers).ToListAsync(ct);
    }

    private static ResultTotals Totals(IEnumerable<LedgerAmount> rows, Scope scope)
    {
        var list = rows.ToList();
        var income = -list.Where(r => r.Kind == nameof(LedgerAccountKind.Income)).Sum(r => r.Total);
        var expenses = list.Where(r => r.Kind == nameof(LedgerAccountKind.Expense)).Sum(r => r.Total);
        return new ResultTotals(income, expenses);
    }

    private async Task<List<MonthPoint>> MonthlyAsync(ReportFilter filter, Scope scope, CancellationToken ct)
    {
        var dateColumn = filter.Regime == ReportRegime.Cash ? "effective_date" : "competence_date";
        var sql = $$"""
            select date_trunc('month', p.{{dateColumn}})::date as month, p.ledger_account_id, l.kind, sum(p.amount) as total
            from postings p
            join ledger_accounts l on l.id = p.ledger_account_id
            where p.workspace_id = {0} and p.{{dateColumn}} between {1} and {2}
              and l.kind in ('Income', 'Expense')
              and p.ledger_account_id = any({3})
              and ({4} or exists (select 1 from postings pa where pa.workspace_id = p.workspace_id and pa.journal_entry_id = p.journal_entry_id and pa.ledger_account_id = any({5})))
            group by 1, 2, 3
            """;
        var rows = await db.Database.SqlQueryRaw<MonthRow>(sql, ctx.WorkspaceId, filter.From, filter.To, scope.CategoryLedgers, scope.AllAccounts, scope.AccountLedgers).ToListAsync(ct);

        var balanceChanges = await db.Database.SqlQuery<MonthBalance>($"""
            select date_trunc('month', p.effective_date)::date as month, sum(p.amount) as total
            from postings p
            where p.workspace_id = {ctx.WorkspaceId} and p.ledger_account_id = any({scope.AccountLedgers}) and p.effective_date <= {filter.To}
            group by 1
            """).ToListAsync(ct);

        var today = clock.Today(ctx.Workspace.TimeZone);
        var points = new List<MonthPoint>();
        for (var m = new DateOnly(filter.From.Year, filter.From.Month, 1); m <= filter.To; m = m.AddMonths(1))
        {
            var monthEnd = m.AddMonths(1).AddDays(-1);
            var inMonth = rows.Where(r => r.Month == m).Select(r => new LedgerAmount(r.LedgerAccountId, r.Kind, r.Total));
            var totals = Totals(inMonth, scope);
            var balanceDate = Min(Min(monthEnd, filter.To), today);
            var closing = balanceChanges.Where(b => b.Month <= new DateOnly(balanceDate.Year, balanceDate.Month, 1)).Sum(b => b.Total);
            var partial = m < filter.From || monthEnd > filter.To;
            points.Add(new MonthPoint(m.Year, m.Month, partial, totals.Income, totals.Expenses, totals.Result, closing));
        }

        return points;
    }

    private sealed record MonthBalance(DateOnly Month, decimal Total);

    private static CategoryDistribution Distribution(IEnumerable<LedgerAmount> rows, Scope scope, CategoryLevel level)
    {
        var shares = rows
            .Where(r => scope.CategoryByLedger.ContainsKey(r.LedgerAccountId))
            .Select(r =>
            {
                var c = scope.CategoryByLedger[r.LedgerAccountId];
                var target = level == CategoryLevel.Root && c.ParentId is { } pid
                    ? scope.CategoryByLedger.Values.FirstOrDefault(x => x.Id == pid) ?? c
                    : c;
                var amount = c.Kind == CategoryKind.Income ? -r.Total : r.Total;
                return (Category: target, Amount: amount);
            })
            .GroupBy(x => x.Category.Id)
            .Select(g => (Category: g.First().Category, Amount: g.Sum(x => x.Amount)))
            .ToList();

        IReadOnlyList<CategoryShare> Build(CategoryKind kind)
        {
            var positive = shares.Where(s => s.Category.Kind == kind && s.Amount > 0).ToList();
            var total = positive.Sum(s => s.Amount);
            return positive
                .OrderByDescending(s => s.Amount)
                .Select(s => new CategoryShare(s.Category.Id, s.Category.Name, s.Category.ParentId, kind, s.Amount, total == 0 ? null : decimal.Round(s.Amount / total * 100m, 2, MidpointRounding.ToEven)))
                .ToList();
        }

        var nonPositive = shares.Where(s => s.Amount <= 0)
            .Select(s => new CategoryShare(s.Category.Id, s.Category.Name, s.Category.ParentId, s.Category.Kind, s.Amount, null))
            .ToList();
        return new CategoryDistribution(Build(CategoryKind.Income), Build(CategoryKind.Expense), nonPositive);
    }

    private async Task<List<Transaction>> PlannedInScopeAsync(Scope scope, DateOnly until, CancellationToken ct)
    {
        var ids = scope.AccountIds.ToArray();
        return await db.Transactions.AsNoTracking()
            .Where(t => t.Status == TransactionStatus.Planned && t.DueDate <= until
                        && (ids.Contains(t.AccountId) || (t.DestinationAccountId != null && ids.Contains(t.DestinationAccountId.Value))))
            .ToListAsync(ct);
    }

    /// <summary>Effect of a planned transaction on the account scope; internal transfers net to zero (RPT-09).</summary>
    private static decimal ScopeEffect(Transaction t, Scope scope)
    {
        var fromIn = scope.AccountIds.Contains(t.AccountId);
        var toIn = t.DestinationAccountId is { } d && scope.AccountIds.Contains(d);
        return t.Type switch
        {
            TransactionType.Income when fromIn => t.Amount,
            TransactionType.Expense when fromIn => -t.Amount,
            TransactionType.Transfer when fromIn && !toIn => -t.Amount,
            TransactionType.Transfer when toIn && !fromIn => t.Amount,
            _ => 0m,
        };
    }

    private static IEnumerable<(DateOnly Start, DateOnly End)> Buckets(DateOnly from, DateOnly to, Granularity g)
    {
        var start = g switch
        {
            Granularity.Week => from.AddDays(-(((int)from.DayOfWeek + 6) % 7)),
            Granularity.Month => new DateOnly(from.Year, from.Month, 1),
            _ => from,
        };
        while (start <= to)
        {
            var next = g switch
            {
                Granularity.Day => start.AddDays(1),
                Granularity.Week => start.AddDays(7),
                _ => start.AddMonths(1),
            };
            yield return (Max(start, from), Min(next.AddDays(-1), to));
            start = next;
        }
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
}
