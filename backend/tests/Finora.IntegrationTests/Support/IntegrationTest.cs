using Finora.Application.Accounts;
using Finora.Application.Ledger;
using Finora.Application.Transactions;
using Finora.Domain.Accounts;
using Finora.Domain.Categories;
using Finora.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Finora.IntegrationTests.Support;

[Collection(PostgresCollection.Name)]
public abstract class IntegrationTest(PostgresFixture fixture) : IAsyncLifetime
{
    protected TestApp App { get; private set; } = null!;

    protected PostgresFixture Fixture => fixture;

    public async ValueTask InitializeAsync() => App = await TestApp.CreateAsync(fixture);

    public async ValueTask DisposeAsync()
    {
        // Every financial test ends with a clean reconciliation (BR-011-35a).
        var divergences = await App.RunAsync(Guid.Empty, null, sp => ((Reconciler)sp.GetService(typeof(Reconciler))!).CheckAsync(null, CancellationToken.None));
        Assert.Empty(divergences);
        await App.DisposeAsync();
    }

    protected static Guid Key() => Guid.NewGuid();

    protected static Task<Guid> CreateAccount(Actor a, string name = "Conta Corrente", decimal initial = 0m, AccountType type = AccountType.Checking) =>
        a.Svc<AccountService, Guid>(async s => (await s.CreateAsync(new CreateAccountInput(Key(), name, type, initial, null, null, null), default)).Id);

    protected static Task<Guid> CategoryId(Actor a, string name) =>
        a.Run(sp => ((Finora.Application.Abstractions.IFinoraDb)sp.GetService(typeof(Finora.Application.Abstractions.IFinoraDb))!)
            .Categories.Where(c => c.Name == name).Select(c => c.Id).SingleAsync());

    protected static Task<Guid> Expense(Actor a, Guid account, Guid category, decimal amount, DateOnly? settlement = null, Guid? key = null) =>
        a.Svc<TransactionService, Guid>(async s => (await s.CreateAsync(new CreateTransactionInput(key ?? Key(), TransactionType.Expense, TransactionStatus.Settled, "Despesa", null, amount, account, category, null, null, settlement), default)).Id);

    protected static Task<Guid> Income(Actor a, Guid account, Guid category, decimal amount, DateOnly? settlement = null) =>
        a.Svc<TransactionService, Guid>(async s => (await s.CreateAsync(new CreateTransactionInput(Key(), TransactionType.Income, TransactionStatus.Settled, "Receita", null, amount, account, category, null, null, settlement), default)).Id);

    protected Task<decimal> Balance(Guid accountId) => App.DbAsync(async db =>
    {
        var ledger = await db.FinancialAccounts.IgnoreQueryFilters().Where(x => x.Id == accountId).Select(x => x.LedgerAccountId).SingleAsync();
        return await db.AccountBalances.IgnoreQueryFilters().Where(b => b.LedgerAccountId == ledger).Select(b => b.Balance).SingleAsync();
    });

    protected Task<decimal> CategoryNet(Guid categoryId) => App.DbAsync(async db =>
    {
        var ledger = await db.Categories.IgnoreQueryFilters().Where(x => x.Id == categoryId).Select(x => x.LedgerAccountId).SingleAsync();
        return await db.AccountBalances.IgnoreQueryFilters().Where(b => b.LedgerAccountId == ledger).Select(b => b.Balance).SingleAsync();
    });

    protected Task<Transaction> Tx(Guid id) => App.DbAsync(db => db.Transactions.IgnoreQueryFilters().AsNoTracking().SingleAsync(t => t.Id == id));
}
