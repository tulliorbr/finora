using Finora.Application.Abstractions;
using Finora.Application.Accounts;
using Finora.Application.Common;
using Finora.Application.Reports;
using Finora.Application.Transactions;
using Finora.Application.Workspaces;
using Finora.Domain.Accounts;
using Finora.Domain.Categories;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;
using HotChocolate.Resolvers;
using HotChocolate.Types.Pagination;
using Microsoft.EntityFrameworkCore;

namespace Finora.Api.GraphQL;

public sealed record Viewer(Guid Id, string DisplayName, string Email, IReadOnlyList<MembershipView> Workspaces);

public sealed record WorkspaceView(Guid Id, string Name, string Currency, string TimeZone, Domain.Workspaces.WorkspaceRole Role)
{
    /// <summary>Optimistic concurrency token for updateWorkspace (BR-012-05).</summary>
    public Task<int> GetVersion(IResolverContext context) =>
        context.RunAsync<IFinoraDb, int>(db => db.Workspaces.AsNoTracking().Where(w => w.Id == Id).Select(w => w.Version).SingleAsync(context.RequestAborted));
}

public sealed record TransactionFilterInput(
    IReadOnlyList<TransactionType>? Types,
    IReadOnlyList<TransactionStatus>? Statuses,
    IReadOnlyList<Guid>? AccountIds,
    IReadOnlyList<Guid>? CategoryIds,
    TransactionDateField? DateField,
    DateOnly? From,
    DateOnly? To,
    bool? Overdue,
    Guid? SeriesId,
    string? Search,
    [property: GraphQLType<DecimalStringType>] decimal? AmountMin,
    [property: GraphQLType<DecimalStringType>] decimal? AmountMax)
{
    public TransactionFilter ToFilter() =>
        new(Types, Statuses, AccountIds, CategoryIds, DateField ?? TransactionDateField.Settlement, From, To, Overdue, SeriesId, Search, AmountMin, AmountMax);
}

public sealed record TransactionOrderInput(TransactionOrderField Field = TransactionOrderField.Date, bool Descending = true);

public sealed record AccountFilterInput(IReadOnlyList<ResourceStatus>? Statuses, IReadOnlyList<AccountType>? Types, string? Search);

public sealed record ReportFilterInput(DateOnly From, DateOnly To, ReportRegime Regime = ReportRegime.Cash, IReadOnlyList<Guid>? AccountIds = null, IReadOnlyList<Guid>? CategoryIds = null)
{
    public ReportFilter ToFilter() => new(From, To, Regime, AccountIds, CategoryIds);
}

public sealed class Query
{
    [GraphQLDescription("Usuário autenticado e seus workspaces (não exige Finora-Workspace-Id).")]
    public Task<Viewer> GetViewer(IResolverContext context) => context.RunAsync(async sp =>
    {
        var ctx = sp.GetRequiredService<RequestContext>();
        var users = await sp.GetRequiredService<IUserDirectory>().GetAsync([ctx.UserId], context.RequestAborted);
        var me = users[ctx.UserId];
        var ws = await sp.GetRequiredService<WorkspaceService>().ListForUserAsync(ctx.UserId, context.RequestAborted);
        return new Viewer(me.Id, me.DisplayName, me.Email, ws);
    }, requireWorkspace: false);

    // Query resolvers must read the request's RequestContext: [Service] in a query resolves a resolver-level scope
    // whose RequestContext is empty (the Settings page always got WORKSPACE_REQUIRED).
    public WorkspaceView GetWorkspace(IResolverContext context)
    {
        var w = context.RequestServices.GetRequiredService<RequestContext>().Workspace;
        return new WorkspaceView(w.Id, w.Name, w.Currency, w.TimeZone, w.Role);
    }

    public Task<IReadOnlyList<MemberView>> GetMembers(IResolverContext context) =>
        context.RunAsync<WorkspaceService, IReadOnlyList<MemberView>>(s => s.MembersAsync(context.RequestAborted));

    [UsePaging(typeof(FinancialAccountType), ConnectionName = "FinancialAccounts", AllowBackwardPagination = true)]
    public Task<Connection<FinancialAccount>> GetAccounts(
        IResolverContext context,
        AccountFilterInput? filter,
        AccountOrderField orderBy = AccountOrderField.Name,
        bool descending = false) =>
        context.RunAsync<AccountQueries, Connection<FinancialAccount>>(async q =>
            (await q.ListAsync(new AccountFilter(filter?.Statuses, filter?.Types, filter?.Search), orderBy, descending, Paging.From(context), context.RequestAborted)).ToConnection());

    public Task<FinancialAccount?> GetAccount(IResolverContext context, Guid id) =>
        context.RunAsync<AccountQueries, FinancialAccount?>(q => q.FindAsync(id, context.RequestAborted));

    [GraphQLType<NonNullType<ListType<NonNullType<CategoryType>>>>]
    public Task<List<Category>> GetCategories(IResolverContext context, CategoryKind? kind, bool includeArchived = false) =>
        context.RunAsync<IFinoraDb, List<Category>>(db =>
        {
            var q = db.Categories.AsNoTracking();
            if (kind is { } k)
            {
                q = q.Where(c => c.Kind == k);
            }

            if (!includeArchived)
            {
                q = q.Where(c => c.Status == ResourceStatus.Active);
            }

            return q.OrderBy(c => c.Kind).ThenBy(c => c.NameKey).Take(500).ToListAsync(context.RequestAborted);
        });

    [UsePaging(typeof(TransactionObjectType), ConnectionName = "Transactions", AllowBackwardPagination = true)]
    public Task<Connection<Transaction>> GetTransactions(IResolverContext context, TransactionFilterInput? filter, TransactionOrderInput? orderBy) =>
        context.RunAsync<TransactionQueries, Connection<Transaction>>(async q =>
        {
            var order = orderBy is null ? new TransactionOrder() : new TransactionOrder(orderBy.Field, orderBy.Descending);
            return (await q.SearchAsync(filter?.ToFilter() ?? new TransactionFilter(), order, Paging.From(context), context.RequestAborted)).ToConnection();
        });

    [GraphQLType<TransactionObjectType>]
    public Task<Transaction?> GetTransaction(IResolverContext context, Guid id) =>
        context.RunAsync<IFinoraDb, Transaction?>(db => db.Transactions.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, context.RequestAborted));

    [GraphQLType<NonNullType<ListType<NonNullType<RecurringSeriesType>>>>]
    public Task<List<RecurringSeries>> GetRecurringSeries(IResolverContext context, bool includeEnded = false) =>
        context.RunAsync<IFinoraDb, List<RecurringSeries>>(db =>
            db.RecurringSeries.AsNoTracking().Where(s => includeEnded || s.Status == SeriesStatus.Active).OrderBy(s => s.Description).Take(500).ToListAsync(context.RequestAborted));

    public Task<DashboardSummary> GetDashboardSummary(IResolverContext context, IReadOnlyList<Guid>? accountIds) =>
        context.RunAsync<ReportService, DashboardSummary>(r => r.DashboardAsync(accountIds, context.RequestAborted));

    [GraphQLDescription("RPT-03..07")]
    public Task<FinancialReport> GetFinancialReport(IResolverContext context, ReportFilterInput filter, CategoryLevel categoryLevel = CategoryLevel.Root) =>
        context.RunAsync<ReportService, FinancialReport>(r => r.FinancialReportAsync(filter.ToFilter(), categoryLevel, context.RequestAborted));

    [GraphQLDescription("RPT-08/09")]
    public Task<CashFlowReport> GetCashFlow(IResolverContext context, DateOnly from, DateOnly to, Granularity granularity, IReadOnlyList<Guid>? accountIds, bool includeProjection = true) =>
        context.RunAsync<ReportService, CashFlowReport>(r => r.CashFlowAsync(from, to, granularity, accountIds, includeProjection, context.RequestAborted));

    [GraphQLDescription("RPT-10")]
    public Task<PeriodComparison> GetPeriodComparison(IResolverContext context, DateOnly aFrom, DateOnly aTo, DateOnly bFrom, DateOnly bTo, ReportRegime regime = ReportRegime.Cash, IReadOnlyList<Guid>? accountIds = null, IReadOnlyList<Guid>? categoryIds = null) =>
        context.RunAsync<ReportService, PeriodComparison>(r => r.CompareAsync(aFrom, aTo, bFrom, bTo, regime, accountIds, categoryIds, context.RequestAborted));
}

internal static class Paging
{
    public static PageRequest From(IResolverContext ctx) =>
        new(ctx.ArgumentValue<int?>("first"), ctx.ArgumentValue<string?>("after"), ctx.ArgumentValue<int?>("last"), ctx.ArgumentValue<string?>("before"));

    public static Connection<T> ToConnection<T>(this Page<T> page)
    {
        var edges = page.Items.Select(i => (IEdge<T>)new Edge<T>(i.Node, i.Cursor)).ToList();
        return new Connection<T>(edges, new ConnectionPageInfo(page.HasNextPage, page.HasPreviousPage, page.StartCursor, page.EndCursor), 0);
    }
}
