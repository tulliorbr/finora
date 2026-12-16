using Finora.Application.Exports;
using Finora.Application.Transactions;
using Finora.Domain.Common;
using Finora.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Finora.IntegrationTests;

public class ExportTests(PostgresFixture fixture) : IntegrationTest(fixture)
{
    [Fact]
    [Trait("BR", "BR-015-23")]
    public async Task Export_over_the_row_limit_fails_before_writing_anything()
    {
        var app = await TestApp.CreateAsync(Fixture, s => s.AddSingleton(new ExportLimits { MaxRows = 2 }));
        try
        {
            var ana = await app.NewWorkspaceAsync();
            var acc = await CreateAccount(ana, "Corrente", 100m);
            var cat = await CategoryId(ana, "Mercado");
            for (var i = 0; i < 3; i++)
            {
                await Expense(ana, acc, cat, 1m);
            }

            var all = new TransactionFilter();
            using var tx = new StringWriter();
            var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => ana.Svc<CsvExporter, int>(async s => { await s.TransactionsAsync(tx, CsvFormat.Standard, all, default); return 0; }));
            Assert.Equal(ErrorCodes.ExportTooLarge, ex.Code);
            Assert.Equal(string.Empty, tx.ToString());

            using var st = new StringWriter();
            var today = DateOnly.FromDateTime(app.Time.GetUtcNow().UtcDateTime);
            ex = await Assert.ThrowsAsync<BusinessRuleException>(() => ana.Svc<CsvExporter, int>(async s => { await s.StatementAsync(st, CsvFormat.Standard, acc, today.AddDays(-30), today, default); return 0; }));
            Assert.Equal(ErrorCodes.ExportTooLarge, ex.Code);
            Assert.Equal(string.Empty, st.ToString());
        }
        finally
        {
            await app.DisposeAsync();
        }
    }
}
