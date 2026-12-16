using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Domain.Accounts;
using Finora.Domain.Categories;
using Finora.Domain.Recurrence;
using GreenDonut;
using Microsoft.EntityFrameworkCore;

namespace Finora.Api.GraphQL;

/// <summary>Base for request-scoped batch loaders that query in their own DbContext (SPEC-012 §6).</summary>
public abstract class ScopedBatchLoader<TValue>(IServiceProvider requestServices, IBatchScheduler scheduler, DataLoaderOptions options)
    : BatchDataLoader<Guid, TValue>(scheduler, options)
{
    protected override async Task<IReadOnlyDictionary<Guid, TValue>> LoadBatchAsync(IReadOnlyList<Guid> keys, CancellationToken cancellationToken)
    {
        var parent = requestServices.GetRequiredService<RequestContext>();
        await using var scope = requestServices.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<RequestContext>().CopyFrom(parent);
        return await LoadAsync(scope.ServiceProvider.GetRequiredService<IFinoraDb>(), scope.ServiceProvider, keys, cancellationToken);
    }

    protected abstract Task<IReadOnlyDictionary<Guid, TValue>> LoadAsync(IFinoraDb db, IServiceProvider services, IReadOnlyList<Guid> keys, CancellationToken ct);
}

public sealed class AccountByIdDataLoader(IServiceProvider sp, IBatchScheduler s, DataLoaderOptions o) : ScopedBatchLoader<FinancialAccount>(sp, s, o)
{
    protected override async Task<IReadOnlyDictionary<Guid, FinancialAccount>> LoadAsync(IFinoraDb db, IServiceProvider services, IReadOnlyList<Guid> keys, CancellationToken ct) =>
        await db.FinancialAccounts.AsNoTracking().Where(a => keys.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
}

public sealed class CategoryByIdDataLoader(IServiceProvider sp, IBatchScheduler s, DataLoaderOptions o) : ScopedBatchLoader<Category>(sp, s, o)
{
    protected override async Task<IReadOnlyDictionary<Guid, Category>> LoadAsync(IFinoraDb db, IServiceProvider services, IReadOnlyList<Guid> keys, CancellationToken ct) =>
        await db.Categories.AsNoTracking().Where(c => keys.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
}

public sealed class SeriesByIdDataLoader(IServiceProvider sp, IBatchScheduler s, DataLoaderOptions o) : ScopedBatchLoader<RecurringSeries>(sp, s, o)
{
    protected override async Task<IReadOnlyDictionary<Guid, RecurringSeries>> LoadAsync(IFinoraDb db, IServiceProvider services, IReadOnlyList<Guid> keys, CancellationToken ct) =>
        await db.RecurringSeries.AsNoTracking().Where(x => keys.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
}

/// <summary>Current balance by ledger account id (projection, BR-011-34).</summary>
public sealed class BalanceByLedgerDataLoader(IServiceProvider sp, IBatchScheduler s, DataLoaderOptions o) : ScopedBatchLoader<decimal>(sp, s, o)
{
    protected override async Task<IReadOnlyDictionary<Guid, decimal>> LoadAsync(IFinoraDb db, IServiceProvider services, IReadOnlyList<Guid> keys, CancellationToken ct) =>
        await db.AccountBalances.AsNoTracking().Where(b => keys.Contains(b.LedgerAccountId)).ToDictionaryAsync(b => b.LedgerAccountId, b => b.Balance, ct);
}

public sealed class UserByIdDataLoader(IServiceProvider sp, IBatchScheduler s, DataLoaderOptions o) : ScopedBatchLoader<UserSummary>(sp, s, o)
{
    protected override Task<IReadOnlyDictionary<Guid, UserSummary>> LoadAsync(IFinoraDb db, IServiceProvider services, IReadOnlyList<Guid> keys, CancellationToken ct) =>
        services.GetRequiredService<IUserDirectory>().GetAsync(keys, ct);
}
