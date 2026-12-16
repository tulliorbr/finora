using Finora.Application.Accounts;
using Finora.Application.Categories;
using Finora.Application.Common;
using Finora.Application.Recurrence;
using Finora.Application.Reports;
using Finora.Application.Transactions;
using Finora.Domain.Common;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;
using Finora.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Finora.IntegrationTests;

/// <summary>Acceptance criteria that had no dedicated test (traceability audit, M13). Data is SIMULATED.</summary>
public class AcceptanceGapTests(PostgresFixture fixture) : IntegrationTest(fixture)
{
    private static Task<Guid> Planned(Actor a, Guid account, Guid category, decimal amount, DateOnly due) =>
        a.Svc<TransactionService, Guid>(async s => (await s.CreateAsync(new CreateTransactionInput(Key(), TransactionType.Expense, TransactionStatus.Planned, "Prevista", null, amount, account, category, null, due, null), default)).Id);

    private static Task<Guid> Transfer(Actor a, Guid from, Guid to, decimal amount, DateOnly date) =>
        a.Svc<TransactionService, Guid>(async s => (await s.CreateTransferAsync(new CreateTransferInput(Key(), TransactionStatus.Settled, from, to, amount, null, null, null, null, date), default)).Id);

    private static Task<Statement> StatementOf(Actor a, Guid accountId, DateOnly from, DateOnly to, int size, string? after = null) =>
        a.Run(async sp =>
        {
            var q = (AccountQueries)sp.GetService(typeof(AccountQueries))!;
            var acc = (await q.FindAsync(accountId, default))!;
            return await q.StatementAsync(acc, from, to, false, new PageRequest(size, after, null, null), default);
        });

    private Task<int> CategoryVersion(Guid id) => App.DbAsync(db => db.Categories.IgnoreQueryFilters().Where(c => c.Id == id).Select(c => c.Version).SingleAsync());

    private Task<List<Transaction>> Occurrences(Guid seriesId) =>
        App.DbAsync(db => db.Transactions.IgnoreQueryFilters().AsNoTracking().Where(t => t.SeriesId == seriesId).OrderBy(t => t.DueDate).ToListAsync());

    private static Task<Guid> MonthlySeries(Actor a, Guid account, Guid category, decimal amount, DateOnly start, int count) =>
        a.Svc<RecurrenceService, Guid>(async s => (await s.CreateAsync(new CreateRecurringSeriesInput(Key(), TransactionType.Expense, "Assinatura", null, amount, account, category, RecurrenceFrequency.Monthly, 1, start, RecurrenceEndType.Count, null, count), default)).Id);

    [Fact]
    [Trait("AC", "AC-007-08")]
    [Trait("AC", "AC-007-09")]
    public async Task Statement_pages_chain_running_balance_and_transfer_shows_in_both_accounts()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var poup = await CreateAccount(ana, "Poupança", 0m);
        var mercado = await CategoryId(ana, "Mercado");
        for (var i = 1; i <= 5; i++)
        {
            await Expense(ana, cc, mercado, 10m * i, new DateOnly(2026, 12, i));
        }

        await Transfer(ana, cc, poup, 100m, new DateOnly(2026, 12, 6));
        DateOnly from = new(2026, 12, 1), to = new(2026, 12, 31);

        var page1 = await StatementOf(ana, cc, from, to, 3);
        Assert.True(page1.Lines.HasNextPage);
        var page2 = await StatementOf(ana, cc, from, to, 3, page1.Lines.Items[^1].Cursor);
        var last1 = page1.Lines.Items[^1].Node;
        var first2 = page2.Lines.Items[0].Node;
        Assert.Equal(last1.RunningBalance + first2.Amount, first2.RunningBalance);

        // AC-007-09: the transfer appears in both statements with the other account as counterpart.
        var ccTransfer = page2.Lines.Items.Select(i => i.Node).Single(l => l.CounterpartKind == CounterpartKind.FinancialAccount);
        Assert.Equal("Poupança", ccTransfer.CounterpartName);
        Assert.Equal(-100m, ccTransfer.Amount);
        var poupLine = Assert.Single((await StatementOf(ana, poup, from, to, 10)).Lines.Items).Node;
        Assert.Equal(CounterpartKind.FinancialAccount, poupLine.CounterpartKind);
        Assert.Equal("Corrente", poupLine.CounterpartName);
        Assert.Equal(100m, poupLine.Amount);
    }

    [Fact]
    [Trait("AC", "AC-008-04")]
    public async Task Category_used_by_planned_cannot_be_archived_until_it_is_cancelled()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 100m);
        var lazer = await CategoryId(ana, "Lazer");
        var planned = await Planned(ana, cc, lazer, 50m, new DateOnly(2026, 12, 20));

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(async () => await ana.Svc<CategoryService, CommandResult>(async s => await s.ArchiveAsync(lazer, await CategoryVersion(lazer), default)));
        Assert.Equal(ErrorCodes.CategoryInUse, ex.Code);

        await ana.Svc<TransactionService, CommandResult>(async s => await s.CancelAsync(new CancelTransactionInput(Key(), planned, (await Tx(planned)).Version, "desisti"), default));
        var version = await CategoryVersion(lazer);
        await ana.Svc<CategoryService, CommandResult>(s => s.ArchiveAsync(lazer, version, default));
        Assert.Equal(Domain.Accounts.ResourceStatus.Archived, await App.DbAsync(db => db.Categories.IgnoreQueryFilters().Where(c => c.Id == lazer).Select(c => c.Status).SingleAsync()));
    }

    [Fact]
    [Trait("AC", "AC-008-06")]
    public async Task Moving_subcategory_changes_root_report_in_all_periods_without_new_entries()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var restaurantes = await CategoryId(ana, "Restaurantes");
        var alimentacao = await CategoryId(ana, "Alimentação");
        var lazer = await CategoryId(ana, "Lazer");
        await Expense(ana, cc, restaurantes, 80m, new DateOnly(2026, 11, 10));
        await Expense(ana, cc, restaurantes, 40m, new DateOnly(2026, 12, 2));
        var entries = await App.DbAsync(db => db.JournalEntries.IgnoreQueryFilters().CountAsync());

        var version = await CategoryVersion(restaurantes);
        await ana.Svc<CategoryService, CommandResult>(s => s.UpdateAsync(new UpdateCategoryInput(restaurantes, version, null, lazer, false, null, null), default));

        Assert.Equal(entries, await App.DbAsync(db => db.JournalEntries.IgnoreQueryFilters().CountAsync()));
        foreach (var (from, to, amount) in new[] { (new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 80m), (new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), 40m) })
        {
            var report = await ana.Svc<ReportService, FinancialReport>(s => s.FinancialReportAsync(new ReportFilter(from, to), CategoryLevel.Root, default));
            var byRoot = report.ByCategory.Expenses.ToDictionary(c => c.CategoryId, c => c.Amount);
            Assert.Equal(amount, byRoot[lazer]);
            Assert.False(byRoot.ContainsKey(alimentacao));
        }
    }

    [Fact]
    [Trait("AC", "AC-009-12")]
    public async Task Running_materialization_twice_creates_no_duplicates()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 0m);
        var cat = await CategoryId(ana, "Lazer");
        var series = await MonthlySeries(ana, cc, cat, 30m, new DateOnly(2027, 1, 5), 24); // beyond the 12-month horizon
        var before = (await Occurrences(series)).Count;

        var first = await ana.Svc<RecurrenceService, int>(s => s.MaterializeWorkspaceAsync(default));
        var second = await ana.Svc<RecurrenceService, int>(s => s.MaterializeWorkspaceAsync(default));
        Assert.Equal(0, first);
        Assert.Equal(0, second);
        var occ = await Occurrences(series);
        Assert.Equal(before, occ.Count);
        Assert.Equal(occ.Count, occ.Select(o => o.OccurrenceIndex).Distinct().Count());

        // Moving the clock forward materializes only the new month, once.
        App.Time.Advance(TimeSpan.FromDays(31));
        var third = await ana.Svc<RecurrenceService, int>(s => s.MaterializeWorkspaceAsync(default));
        var fourth = await ana.Svc<RecurrenceService, int>(s => s.MaterializeWorkspaceAsync(default));
        Assert.Equal(1, third);
        Assert.Equal(0, fourth);
        occ = await Occurrences(series);
        Assert.Equal(before + 1, occ.Count);
        Assert.Equal(occ.Count, occ.Select(o => o.OccurrenceIndex).Distinct().Count());
    }

    [Fact]
    [Trait("AC", "AC-009-13")]
    public async Task This_and_future_edit_splits_the_series_and_preserves_past_settled_and_exceptions()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 10000m);
        var cat = await CategoryId(ana, "Lazer");
        var series = await MonthlySeries(ana, cc, cat, 100m, new DateOnly(2027, 1, 10), 6);
        var occ = await Occurrences(series);
        Assert.Equal(6, occ.Count);

        // Occurrence 5 settled in advance; occurrence 6 edited alone (exception).
        await ana.Svc<TransactionService, CommandResult>(s => s.SettleAsync(new SettleTransactionInput(Key(), occ[4].Id, occ[4].Version, App.Today, null, null), default));
        await ana.Svc<TransactionService, CommandResult>(s => s.UpdateAsync(new UpdateTransactionInput(occ[5].Id, occ[5].Version, SeriesEditScope.This, "Ajustada", null, 130m, null, null, null, null), default));

        var fourth = await Tx(occ[3].Id);
        await ana.Svc<TransactionService, CommandResult>(s => s.UpdateAsync(new UpdateTransactionInput(fourth.Id, fourth.Version, SeriesEditScope.ThisAndFuture, null, null, 150m, null, null, null, null), default));

        var original = await Occurrences(series);
        Assert.All(original.Take(3), o => Assert.Equal((TransactionStatus.Planned, 100m), (o.Status, o.Amount)));
        Assert.Equal(TransactionStatus.Cancelled, original[3].Status);
        Assert.Equal(TransactionStatus.Settled, original[4].Status); // future settled: untouched
        Assert.Equal((TransactionStatus.Planned, 130m, true), (original[5].Status, original[5].Amount, original[5].IsSeriesException));

        var (oldSeries, newSeries) = await App.DbAsync(async db => (
            await db.RecurringSeries.IgnoreQueryFilters().SingleAsync(s => s.Id == series),
            await db.RecurringSeries.IgnoreQueryFilters().SingleAsync(s => s.SplitFromSeriesId == series)));
        Assert.Equal(SeriesStatus.Ended, oldSeries.Status);
        Assert.Equal(occ[3].DueDate!.Value.AddDays(-1), oldSeries.UntilDate);
        Assert.Equal(occ[3].DueDate, newSeries.StartDate);
        var regenerated = await Occurrences(newSeries.Id);
        Assert.Equal(occ[3].DueDate, regenerated[0].DueDate);
        Assert.All(regenerated, o => Assert.Equal(150m, o.Amount));

        // No date may end up with two live occurrences: the settled 5th and the 6th exception already cover theirs.
        var live = original.Concat(regenerated).Where(o => o.Status != TransactionStatus.Cancelled).GroupBy(o => o.DueDate).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.True(live.Count == 0, $"duplicated live occurrences on: {string.Join(", ", live)}");
    }

    [Fact]
    [Trait("AC", "AC-009-14")]
    public async Task All_edit_does_not_touch_settled_or_cancelled_occurrences()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 10000m);
        var cat = await CategoryId(ana, "Lazer");
        var series = await MonthlySeries(ana, cc, cat, 100m, new DateOnly(2027, 1, 10), 4);
        var occ = await Occurrences(series);
        await ana.Svc<TransactionService, CommandResult>(s => s.SettleAsync(new SettleTransactionInput(Key(), occ[0].Id, occ[0].Version, App.Today, null, null), default));
        await ana.Svc<TransactionService, CommandResult>(s => s.CancelAsync(new CancelTransactionInput(Key(), occ[1].Id, occ[1].Version, null), default));

        var third = await Tx(occ[2].Id);
        await ana.Svc<TransactionService, CommandResult>(s => s.UpdateAsync(new UpdateTransactionInput(third.Id, third.Version, SeriesEditScope.All, "Nova descrição", null, 120m, null, null, null, null), default));

        var after = await Occurrences(series);
        Assert.Equal((TransactionStatus.Settled, 100m, "Assinatura"), (after[0].Status, after[0].Amount, after[0].Description));
        Assert.Equal((TransactionStatus.Cancelled, 100m, "Assinatura"), (after[1].Status, after[1].Amount, after[1].Description));
        Assert.All(after.Skip(2), o => Assert.Equal((120m, "Nova descrição"), (o.Amount, o.Description)));
        Assert.Equal(10000m - 100m, await Balance(cc));
    }

    [Fact]
    [Trait("AC", "AC-009-15")]
    public async Task Filter_by_parent_category_includes_subcategories()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var alimentacao = await CategoryId(ana, "Alimentação");
        var mercado = await CategoryId(ana, "Mercado");
        var restaurantes = await CategoryId(ana, "Restaurantes");
        var lazer = await CategoryId(ana, "Lazer");
        var expected = new[] { await Expense(ana, cc, alimentacao, 1m), await Expense(ana, cc, mercado, 2m), await Expense(ana, cc, restaurantes, 3m) };
        await Expense(ana, cc, lazer, 4m);

        var page = await ana.Svc<TransactionQueries, Page<Transaction>>(q => q.SearchAsync(new TransactionFilter(CategoryIds: [alimentacao]), new TransactionOrder(), new PageRequest(25, null, null, null), default));
        Assert.Equal(expected.Order(), page.Items.Select(i => i.Node.Id).Order());
    }

    [Theory]
    [Trait("AC", "AC-011-14")]
    [Trait("AC", "AC-011-15")]
    [InlineData("UTC")]
    [InlineData("Asia/Tokyo")]
    [InlineData("America/Sao_Paulo")]
    public async Task Today_follows_the_workspace_time_zone_whatever_the_server_zone(string serverZone)
    {
        // 2026-03-01T02:30Z = 28/02 23:30 in São Paulo; the "server" zone is the TimeProvider's local zone.
        var time = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(new DateTimeOffset(2026, 3, 1, 2, 30, 0, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById(serverZone));
        await App.DisposeAsync();
        App = await TestApp.CreateAsync(Fixture, s => s.AddSingleton<TimeProvider>(time));
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 100m);
        var mercado = await CategoryId(ana, "Mercado");

        Assert.Equal(new DateOnly(2026, 2, 28), await ana.Run(sp => Task.FromResult(((WorkspaceClock)sp.GetService(typeof(WorkspaceClock))!).Today("America/Sao_Paulo"))));
        var ex = await Assert.ThrowsAnyAsync<DomainException>(() => Expense(ana, cc, mercado, 10m, new DateOnly(2026, 3, 1)));
        Assert.Equal(ErrorCodes.DateInFuture, ex.Code);
        await Expense(ana, cc, mercado, 10m, new DateOnly(2026, 2, 28));
        Assert.Equal(90m, await Balance(cc));
    }

    [Fact]
    [Trait("AC", "AC-015-04")]
    public async Task Reversal_in_a_later_month_reduces_that_month_in_both_regimes()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var mercado = await CategoryId(ana, "Mercado");
        var tx = await ana.Svc<TransactionService, Guid>(async s => (await s.CreateAsync(new CreateTransactionInput(Key(), TransactionType.Expense, TransactionStatus.Settled, "Compra", null, 200m, cc, mercado, new DateOnly(2026, 11, 10), null, new DateOnly(2026, 11, 10)), default)).Id);
        await ana.Svc<TransactionService, CommandResult>(s => s.ReverseAsync(new ReverseTransactionInput(Key(), tx, 1, 50m, new DateOnly(2026, 12, 2), "devolução"), default));

        foreach (var regime in new[] { ReportRegime.Cash, ReportRegime.Competence })
        {
            var nov = await ana.Svc<ReportService, FinancialReport>(s => s.FinancialReportAsync(new ReportFilter(new(2026, 11, 1), new(2026, 11, 30), regime), CategoryLevel.Leaf, default));
            var dec = await ana.Svc<ReportService, FinancialReport>(s => s.FinancialReportAsync(new ReportFilter(new(2026, 12, 1), new(2026, 12, 31), regime), CategoryLevel.Leaf, default));
            Assert.Equal(200m, nov.Totals.Expenses);
            Assert.Equal(200m, nov.ByCategory.Expenses.Single(c => c.CategoryId == mercado).Amount);
            Assert.Equal(-50m, dec.Totals.Expenses);
            Assert.Equal(-50m, dec.ByCategory.Expenses.Concat(dec.ByCategory.NonPositive).Single(c => c.CategoryId == mercado).Amount);
        }
    }

    [Fact]
    [Trait("AC", "AC-015-06")]
    public async Task Overdue_planned_is_open_item_and_projected_today_but_never_income_or_expense()
    {
        var ana = await App.NewWorkspaceAsync();
        var cc = await CreateAccount(ana, "Corrente", 1000m);
        var mercado = await CategoryId(ana, "Mercado");
        await Planned(ana, cc, mercado, 70m, new DateOnly(2026, 12, 1)); // overdue (today = 2026-12-15)

        var open = await ana.Svc<ReportService, OpenItems>(s => s.OpenItemsAsync(new DateOnly(2026, 12, 31), null, default));
        Assert.Equal((1, 70m), (open.OverduePayableCount, open.OverduePayableTotal));

        var flow = await ana.Svc<ReportService, CashFlowReport>(s => s.CashFlowAsync(new(2026, 12, 1), new(2026, 12, 31), Granularity.Day, null, true, default));
        var today = flow.Buckets.Single(b => b.Start == App.Today);
        Assert.Equal(70m, today.ProjectedOutflows);
        Assert.Equal(0m, flow.Buckets.Single(b => b.Start == new DateOnly(2026, 12, 1)).ProjectedOutflows);

        var result = await ana.Svc<ReportService, ResultTotals>(s => s.ResultAsync(new ReportFilter(new(2026, 12, 1), new(2026, 12, 31)), default));
        Assert.Equal(0m, result.Expenses);
        var byCategory = await ana.Svc<ReportService, FinancialReport>(s => s.FinancialReportAsync(new ReportFilter(new(2026, 12, 1), new(2026, 12, 31)), CategoryLevel.Leaf, default));
        Assert.DoesNotContain(byCategory.ByCategory.Expenses.Concat(byCategory.ByCategory.NonPositive), c => c.CategoryId == mercado);
    }
}
