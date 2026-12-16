using Finora.Application.Accounts;
using Finora.Application.Common;
using Finora.Application.Recurrence;
using Finora.Application.Reports;
using Finora.Application.Transactions;
using Finora.Domain.Common;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;
using Finora.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Finora.IntegrationTests;

public class QueriesAndReportsTests(PostgresFixture fixture) : IntegrationTest(fixture)
{
    private static readonly DateOnly D1 = new(2026, 11, 5);
    private static readonly DateOnly D2 = new(2026, 12, 3);

    private static Task<Guid> Planned(Actor a, TransactionType type, Guid account, Guid category, decimal amount, DateOnly due) =>
        a.Svc<TransactionService, Guid>(async s => (await s.CreateAsync(new CreateTransactionInput(Key(), type, TransactionStatus.Planned, "Prevista", null, amount, account, category, null, due, null), default)).Id);

    private static Task<Guid> Transfer(Actor a, Guid from, Guid to, decimal amount, DateOnly date) =>
        a.Svc<TransactionService, Guid>(async s => (await s.CreateTransferAsync(new CreateTransferInput(Key(), TransactionStatus.Settled, from, to, amount, null, null, null, null, date), default)).Id);

    [Fact]
    [Trait("AC", "AC-015-01")]
    [Trait("AC", "AC-015-02")]
    public async Task Result_counts_income_and_expense_but_not_transfers_or_opening()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var poup = await CreateAccount(ana, "Poupança", 0m);
        var salario = await CategoryId(ana, "Salário");
        var mercado = await CategoryId(ana, "Mercado");
        await Income(ana, cc, salario, 5000m, D2);
        await Expense(ana, cc, mercado, 300.10m, D2);
        await Transfer(ana, cc, poup, 1000m, D2);

        var r = await ana.Svc<ReportService, ResultTotals>(s => s.ResultAsync(new ReportFilter(new(2026, 12, 1), new(2026, 12, 31)), default));
        Assert.Equal(5000m, r.Income);
        Assert.Equal(300.10m, r.Expenses);
        Assert.Equal(4699.90m, r.Result);

        var bal = await ana.Svc<ReportService, ConsolidatedBalance>(s => s.ConsolidatedAsync(App.Today, null, default));
        Assert.Equal(1000m + 5000m - 300.10m, bal.Total);
    }

    [Fact]
    [Trait("AC", "AC-015-03")]
    public async Task Reversal_reduces_expense_in_the_reversal_month_and_reclassification_moves_amount()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var mercado = await CategoryId(ana, "Mercado");
        var lazer = await CategoryId(ana, "Lazer");
        var tx = await Expense(ana, cc, mercado, 100m, D1);
        await ana.Svc<TransactionService, CommandResult>(s => s.ReverseAsync(new ReverseTransactionInput(Key(), tx, 1, 40m, D2, "devolução parcial"), default));

        var nov = await ana.Svc<ReportService, ResultTotals>(s => s.ResultAsync(new ReportFilter(new(2026, 11, 1), new(2026, 11, 30)), default));
        var dec = await ana.Svc<ReportService, ResultTotals>(s => s.ResultAsync(new ReportFilter(new(2026, 12, 1), new(2026, 12, 31)), default));
        Assert.Equal(100m, nov.Expenses);
        Assert.Equal(-40m, dec.Expenses);

        var version = (await Tx(tx)).Version;
        await ana.Svc<TransactionService, CommandResult>(s => s.ReclassifyAsync(new ReclassifyTransactionInput(Key(), tx, version, lazer, null), default));
        var report = await ana.Svc<ReportService, FinancialReport>(s => s.FinancialReportAsync(new ReportFilter(new(2026, 11, 1), new(2026, 12, 31)), CategoryLevel.Leaf, default));
        Assert.Equal(60m, report.Totals.Expenses);
        var byCat = report.ByCategory.Expenses.Concat(report.ByCategory.NonPositive).ToDictionary(c => c.CategoryId, c => c.Amount);
        Assert.Equal(60m, byCat[lazer]);
        Assert.Equal(0m, byCat.GetValueOrDefault(mercado));
        Assert.Equal(940m, await Balance(cc));
    }

    [Fact]
    [Trait("AC", "AC-015-05")]
    public async Task Cash_and_competence_regimes_differ_by_date_used()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 0m);
        var aluguel = await CategoryId(ana, "Aluguel");
        await ana.Svc<TransactionService, Guid>(async s => (await s.CreateAsync(new CreateTransactionInput(Key(), TransactionType.Expense, TransactionStatus.Settled, "Aluguel nov", null, 1500m, cc, aluguel, new DateOnly(2026, 11, 1), null, D2), default)).Id);
        var cashNov = await ana.Svc<ReportService, ResultTotals>(s => s.ResultAsync(new ReportFilter(new(2026, 11, 1), new(2026, 11, 30), ReportRegime.Cash), default));
        var compNov = await ana.Svc<ReportService, ResultTotals>(s => s.ResultAsync(new ReportFilter(new(2026, 11, 1), new(2026, 11, 30), ReportRegime.Competence), default));
        Assert.Equal(0m, cashNov.Expenses);
        Assert.Equal(1500m, compNov.Expenses);
    }

    [Fact]
    [Trait("AC", "AC-015-07")]
    [Trait("AC", "AC-015-02")]
    public async Task Account_filter_excludes_internal_transfers_from_cash_flow_but_keeps_external()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var poup = await CreateAccount(ana, "Poupança", 0m);
        var mercado = await CategoryId(ana, "Mercado");
        await Transfer(ana, cc, poup, 200m, D2);
        await Expense(ana, cc, mercado, 50m, D2);

        var all = await ana.Svc<ReportService, CashFlowReport>(s => s.CashFlowAsync(new(2026, 12, 1), new(2026, 12, 31), Granularity.Month, null, false, default));
        var bucket = Assert.Single(all.Buckets);
        Assert.Equal(1000m, bucket.Inflows); // opening entry on today (RPT-08 counts it; only internal transfers are excluded)
        Assert.Equal(50m, bucket.Outflows);
        Assert.Equal(0m, bucket.OpeningBalance);
        Assert.Equal(950m, bucket.ClosingBalance);

        var onlyCc = await ana.Svc<ReportService, CashFlowReport>(s => s.CashFlowAsync(new(2026, 12, 1), new(2026, 12, 31), Granularity.Month, [cc], false, default));
        Assert.Equal(250m, onlyCc.Buckets[0].Outflows);
        Assert.Equal(750m, onlyCc.Buckets[0].ClosingBalance);
    }

    [Fact]
    [Trait("AC", "AC-015-09")]
    [Trait("AC", "AC-015-06")]
    public async Task Projection_includes_overdue_planned_and_dashboard_is_consistent()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var mercado = await CategoryId(ana, "Mercado");
        var salario = await CategoryId(ana, "Salário");
        await Planned(ana, TransactionType.Expense, cc, mercado, 100m, new(2026, 12, 10)); // overdue
        await Planned(ana, TransactionType.Income, cc, salario, 3000m, new(2026, 12, 20));
        await Planned(ana, TransactionType.Expense, cc, mercado, 999m, new(2027, 1, 20)); // outside month

        var dash = await ana.Svc<ReportService, DashboardSummary>(s => s.DashboardAsync(null, default));
        Assert.Equal(1000m, dash.Balance.Total);
        Assert.Equal(1000m - 100m + 3000m, dash.ProjectedMonthEndBalance);
        Assert.Equal(1, dash.OpenUntilMonthEnd.OverduePayableCount);
        Assert.Equal(100m, dash.OpenUntilMonthEnd.OverduePayableTotal);
        Assert.Equal(3000m, dash.OpenUntilMonthEnd.ReceivableTotal);
        Assert.Equal(6, dash.LastSixMonths.Count);

        var overdue = await ana.Run(async sp =>
        {
            var q = sp.GetService(typeof(TransactionQueries)) as TransactionQueries;
            return await q!.SearchAsync(new TransactionFilter(Overdue: true), new TransactionOrder(), new PageRequest(10, null, null, null), default);
        });
        Assert.Single(overdue.Items);
    }

    [Fact]
    public async Task Date_field_filters_on_settlement_or_due_date_so_planned_items_are_included()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var poupanca = await CreateAccount(ana, "Poupança", 0m);
        var mercado = await CategoryId(ana, "Mercado");
        await Transfer(ana, cc, poupanca, 10m, new(2026, 12, 3)); // settled, inside
        await Planned(ana, TransactionType.Expense, cc, mercado, 20m, new(2026, 12, 20)); // planned, inside
        await Planned(ana, TransactionType.Expense, cc, mercado, 30m, new(2027, 6, 20)); // planned, after the range

        Task<Page<Transaction>> Search(TransactionDateField field) => ana.Svc<TransactionQueries, Page<Transaction>>(q =>
            q.SearchAsync(new TransactionFilter(DateField: field, From: new(2026, 12, 1), To: new(2027, 1, 31)), new TransactionOrder(), new PageRequest(10, null, null, null), default));

        Assert.Equal([10m], (await Search(TransactionDateField.Settlement)).Items.Select(i => i.Node.Amount));
        Assert.Equal([20m, 10m], (await Search(TransactionDateField.Date)).Items.Select(i => i.Node.Amount));
    }

    [Fact]
    [Trait("AC", "AC-015-10")]
    public async Task Comparison_returns_null_percentage_when_base_is_zero()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var mercado = await CategoryId(ana, "Mercado");
        await Expense(ana, cc, mercado, 80m, D1);
        await Expense(ana, cc, mercado, 100m, D2);
        var cmp = await ana.Svc<ReportService, PeriodComparison>(s => s.CompareAsync(new(2026, 11, 1), new(2026, 11, 30), new(2026, 12, 1), new(2026, 12, 31), ReportRegime.Cash, null, null, default));
        Assert.Equal(20m, cmp.Expenses.Delta);
        Assert.Equal(25m, cmp.Expenses.DeltaPercent);
        Assert.Null(cmp.Income.DeltaPercent);
    }

    [Fact]
    public async Task Report_period_longer_than_five_years_is_rejected()
    {
        var ana = await App.NewWorkspaceAsync();
        var ex = await Assert.ThrowsAsync<ValidationException>(() => ana.Svc<ReportService, ResultTotals>(s => s.ResultAsync(new ReportFilter(new(2020, 1, 1), new(2026, 1, 1)), default)));
        Assert.Equal(ErrorCodes.PeriodTooLong, ex.Code);
    }

    [Fact]
    [Trait("AC", "AC-007-10")]
    [Trait("AC", "AC-007-07")]
    public async Task Statement_has_running_balance_and_counterparts()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await ana.Svc<AccountService, Guid>(async s => (await s.CreateAsync(new CreateAccountInput(Key(), "Corrente", Domain.Accounts.AccountType.Checking, 100m, new DateOnly(2026, 10, 1), null, null), default)).Id);
        var poup = await CreateAccount(ana, "Poupança", 0m);
        var mercado = await CategoryId(ana, "Mercado");
        await Expense(ana, cc, mercado, 30m, D1);
        await Transfer(ana, cc, poup, 20m, D2);
        var st = await ana.Run(async sp =>
        {
            var q = (AccountQueries)sp.GetService(typeof(AccountQueries))!;
            var acc = (await q.FindAsync(cc, default))!;
            return await q.StatementAsync(acc, new(2026, 11, 1), new(2026, 12, 31), false, new PageRequest(10, null, null, null), default);
        });
        Assert.Equal(new StatementSummary(100m, 0m, 50m, 50m), st.Summary);
        var lines = st.Lines.Items.Select(i => i.Node).ToList();
        Assert.Equal([70m, 50m], lines.Select(l => l.RunningBalance));
        Assert.Equal("Mercado", lines.First(l => l.TransactionId != null).CounterpartName);
        Assert.Equal(CounterpartKind.FinancialAccount, lines[^1].CounterpartKind);
        Assert.Equal("Poupança", lines[^1].CounterpartName);
    }

    [Fact]
    [Trait("AC", "AC-009-16")]
    public async Task Keyset_pagination_is_stable_under_concurrent_inserts_and_does_not_repeat()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 10000m);
        var mercado = await CategoryId(ana, "Mercado");
        for (var i = 0; i < 12; i++)
        {
            await Expense(ana, cc, mercado, 1m + i, D2);
        }

        Task<Page<Transaction>> Fetch(string? after) => ana.Run(sp =>
            ((TransactionQueries)sp.GetService(typeof(TransactionQueries))!).SearchAsync(new TransactionFilter(), new TransactionOrder(), new PageRequest(5, after, null, null), default));

        var seen = new List<Guid>();
        var page = await Fetch(null);
        seen.AddRange(page.Items.Select(i => i.Node.Id));
        await Expense(ana, cc, mercado, 99m, D2); // inserted between page fetches
        while (page.HasNextPage)
        {
            page = await Fetch(page.EndCursor);
            seen.AddRange(page.Items.Select(i => i.Node.Id));
        }

        Assert.Equal(seen.Count, seen.Distinct().Count());
        Assert.True(seen.Count >= 12);

        var byAmount = await ana.Run(sp =>
            ((TransactionQueries)sp.GetService(typeof(TransactionQueries))!).SearchAsync(new TransactionFilter(AmountMin: 5m, Search: "desp"), new TransactionOrder(TransactionOrderField.Amount, false), new PageRequest(100, null, null, null), default));
        Assert.Equal(byAmount.Items.Select(i => i.Node.Amount).Order(), byAmount.Items.Select(i => i.Node.Amount));
        Assert.All(byAmount.Items, i => Assert.True(i.Node.Amount >= 5m));
    }

    [Fact]
    [Trait("AC", "AC-009-17")]
    public async Task Page_size_above_limit_is_rejected()
    {
        var ana = await App.NewWorkspaceAsync();
        var ex = await Assert.ThrowsAsync<ValidationException>(() => ana.Run(sp =>
            ((TransactionQueries)sp.GetService(typeof(TransactionQueries))!).SearchAsync(new TransactionFilter(), new TransactionOrder(), new PageRequest(101, null, null, null), default)));
        Assert.Equal(ErrorCodes.PageSizeExceeded, ex.Code);
    }

    [Fact]
    [Trait("AC", "AC-009-20")]
    public async Task Monthly_series_materializes_occurrences_and_settling_one_posts_it()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var moradia = await CategoryId(ana, "Aluguel");
        var series = await ana.Svc<RecurrenceService, Guid>(async s => (await s.CreateAsync(new CreateRecurringSeriesInput(Key(), TransactionType.Expense, "Aluguel", null, 1200m, cc, moradia, RecurrenceFrequency.Monthly, 1, new DateOnly(2027, 1, 31), RecurrenceEndType.Count, null, 4), default)).Id);
        var occ = await App.DbAsync(db => db.Transactions.IgnoreQueryFilters().Where(t => t.SeriesId == series).OrderBy(t => t.DueDate).ToListAsync());
        Assert.Equal([new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 31), new DateOnly(2027, 4, 30)], occ.Select(o => o.DueDate!.Value));
        Assert.Equal(1000m, await Balance(cc));

        await ana.Svc<TransactionService, CommandResult>(s => s.SettleAsync(new SettleTransactionInput(Key(), occ[0].Id, occ[0].Version, App.Today, null, null), default));
        Assert.Equal(-200m, await Balance(cc));
    }
}
