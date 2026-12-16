using Finora.Application.Ledger;
using Finora.Domain.Accounts;
using Finora.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Finora.IntegrationTests;

/// <summary>BR-011-30: the suffix strategy (projection − Σ after date) must equal the plain prefix sum for every date.</summary>
public class BalanceReaderTests(PostgresFixture fixture) : IntegrationTest(fixture)
{
    [Fact]
    [Trait("BR", "BR-011-30")]
    public async Task Balance_at_date_matches_direct_sum_for_old_and_recent_dates()
    {
        var ana = await App.NewWorkspaceAsync();
        var today = DateOnly.FromDateTime(App.Time.GetLocalNow().Date);
        var acc = await ana.Svc<Application.Accounts.AccountService, Guid>(async s =>
            (await s.CreateAsync(new Application.Accounts.CreateAccountInput(Key(), "Corrente", AccountType.Checking, 1000m, today.AddYears(-3), null, null), default)).Id);
        var other = await CreateAccount(ana, "Poupança", 50m);
        var cat = await CategoryId(ana, "Mercado");
        var dates = new[] { -1000, -800, -500, -401, -399, -200, -30, -1, 0 }.Select(d => today.AddDays(d)).ToArray();
        var amount = 1m;
        foreach (var d in dates)
        {
            await Expense(ana, acc, cat, amount += 3.17m, d);
        }

        var ledgers = await App.DbAsync(db => db.FinancialAccounts.IgnoreQueryFilters().Where(a => a.Id == acc || a.Id == other).Select(a => a.LedgerAccountId).ToArrayAsync());
        var probes = dates.Concat([today.AddYears(-3).AddDays(-1), today.AddYears(-3), today.AddDays(-402), today.AddDays(-400), today.AddDays(5)]).ToArray();
        foreach (var d in probes)
        {
            var expected = await App.DbAsync(db => db.Postings.IgnoreQueryFilters().Where(p => ledgers.Contains(p.LedgerAccountId) && p.EffectiveDate <= d)
                .GroupBy(p => p.LedgerAccountId).Select(g => new { g.Key, T = g.Sum(p => p.Amount) }).ToDictionaryAsync(x => x.Key, x => x.T));
            var actual = await ana.Svc<BalanceReader, Dictionary<Guid, decimal>>(r => r.AtAsync(ledgers, d, default));
            foreach (var l in ledgers)
            {
                Assert.Equal(expected.GetValueOrDefault(l), actual.GetValueOrDefault(l));
            }
        }

        var totals = await ana.Svc<BalanceReader, Dictionary<DateOnly, decimal>>(r => r.TotalsAtAsync(ledgers, probes, default));
        var recent = await ana.Svc<BalanceReader, Dictionary<DateOnly, decimal>>(r => r.TotalsAtAsync(ledgers, probes.Where(p => p >= today.AddDays(-30)).ToArray(), default));
        foreach (var d in probes)
        {
            var expected = await App.DbAsync(db => db.Postings.IgnoreQueryFilters().Where(p => ledgers.Contains(p.LedgerAccountId) && p.EffectiveDate <= d).SumAsync(p => (decimal?)p.Amount)) ?? 0m;
            Assert.Equal(expected, totals[d]);
            if (recent.TryGetValue(d, out var r))
            {
                Assert.Equal(expected, r);
            }
        }
    }
}
