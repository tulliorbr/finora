using Microsoft.EntityFrameworkCore;
using Finora.Application.Abstractions;
using Finora.Application.Accounts;
using Finora.Application.Common;
using Finora.Application.Reports;
using Finora.Application.Workspaces;
using Finora.Domain.Accounts;
using Finora.Domain.Categories;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;

namespace Finora.Api.GraphQL;

public sealed class FinancialAccountType : ObjectType<FinancialAccount>
{
    protected override void Configure(IObjectTypeDescriptor<FinancialAccount> d)
    {
        d.Name("FinancialAccount");
        d.BindFieldsExplicitly();
        d.Field(a => a.Id);
        d.Field(a => a.Name);
        d.Field(a => a.Type);
        d.Field(a => a.Currency);
        d.Field(a => a.OpeningDate);
        d.Field(a => a.InitialBalance).Type<NonNullType<DecimalStringType>>();
        d.Field(a => a.Color);
        d.Field(a => a.Icon);
        d.Field(a => a.Status);
        d.Field(a => a.ArchivedAt);
        d.Field(a => a.Version);
        d.Field(a => a.CreatedAt);
        d.Field("currentBalance").Cost(1)
            .Type<NonNullType<DecimalStringType>>()
            .Description("Saldo atual (Σ partidas liquidadas, BR-011-34).")
            .Resolve(async ctx =>
            {
                var a = ctx.Parent<FinancialAccount>();
                return await ctx.DataLoader<BalanceByLedgerDataLoader>().LoadAsync(a.LedgerAccountId, ctx.RequestAborted);
            });
        d.Field("balanceAt")
            .Argument("date", x => x.Type<NonNullType<LocalDateType>>())
            .Type<NonNullType<DecimalStringType>>()
            .Description("Saldo em uma data (BR-011-30).")
            .Resolve(ctx =>
            {
                var a = ctx.Parent<FinancialAccount>();
                var date = ctx.ArgumentValue<DateOnly>("date");
                return ctx.RunAsync<AccountQueries, decimal>(q => q.BalanceAtAsync(a.LedgerAccountId, date, ctx.RequestAborted));
            });
        d.Field("projectedBalance")
            .Argument("date", x => x.Type<NonNullType<LocalDateType>>())
            .Type<NonNullType<DecimalStringType>>()
            .Description("Saldo atual + previstas com vencimento até a data, inclusive vencidas (BR-011-32).")
            .Resolve(ctx =>
            {
                var a = ctx.Parent<FinancialAccount>();
                var date = ctx.ArgumentValue<DateOnly>("date");
                return ctx.RunAsync<AccountQueries, decimal>(q => q.ProjectedBalanceAsync(a, date, ctx.RequestAborted));
            });
        d.Field("statement")
            .Argument("from", x => x.Type<NonNullType<LocalDateType>>())
            .Argument("to", x => x.Type<NonNullType<LocalDateType>>())
            .Argument("includePlanned", x => x.Type<NonNullType<BooleanType>>().DefaultValue(false))
            .Argument("first", x => x.Type<IntType>())
            .Argument("after", x => x.Type<StringType>())
            .Type<NonNullType<ObjectType<StatementResult>>>()
            .Cost(50)
            .Resolve(async ctx =>
            {
                var a = ctx.Parent<FinancialAccount>();
                var page = new PageRequest(ctx.ArgumentValue<int?>("first"), ctx.ArgumentValue<string?>("after"), null, null);
                var st = await ctx.RunAsync<AccountQueries, Statement>(q => q.StatementAsync(a, ctx.ArgumentValue<DateOnly>("from"), ctx.ArgumentValue<DateOnly>("to"), ctx.ArgumentValue<bool>("includePlanned"), page, ctx.RequestAborted));
                return new StatementResult(st.Summary, st.Lines.Items.Select(i => new StatementEdge(i.Cursor, i.Node)).ToList(), new PageInfoResult(st.Lines.HasNextPage, st.Lines.HasPreviousPage, st.Lines.StartCursor, st.Lines.EndCursor), st.Planned);
            });
    }
}

public sealed record StatementEdge(string Cursor, StatementLine Node);

public sealed record PageInfoResult(bool HasNextPage, bool HasPreviousPage, string? StartCursor, string? EndCursor);

public sealed record StatementResult(StatementSummary Summary, IReadOnlyList<StatementEdge> Edges, PageInfoResult PageInfo, IReadOnlyList<Transaction> Planned);

public sealed class StatementSummaryType : ObjectType<StatementSummary>
{
    protected override void Configure(IObjectTypeDescriptor<StatementSummary> d)
    {
        d.Field(x => x.OpeningBalance).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Inflows).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Outflows).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.ClosingBalance).Type<NonNullType<DecimalStringType>>();
    }
}

public sealed class StatementLineType : ObjectType<StatementLine>
{
    protected override void Configure(IObjectTypeDescriptor<StatementLine> d)
    {
        d.Field(x => x.PostingId);
        d.Field(x => x.JournalEntryId);
        d.Field(x => x.TransactionId);
        d.Field(x => x.CounterpartId);
        d.Field(x => x.Amount).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.RunningBalance).Type<NonNullType<DecimalStringType>>();
    }
}

public sealed class CategoryType : ObjectType<Category>
{
    protected override void Configure(IObjectTypeDescriptor<Category> d)
    {
        d.Name("Category");
        d.BindFieldsExplicitly();
        d.Field(c => c.Id);
        d.Field(c => c.Kind);
        d.Field(c => c.Name);
        d.Field(c => c.ParentId);
        d.Field(c => c.Color);
        d.Field(c => c.Icon);
        d.Field(c => c.Status);
        d.Field(c => c.IsSystemDefault);
        d.Field(c => c.Version);
        d.Field("parent").Type<CategoryType>().Cost(1).Resolve(async ctx =>
        {
            var c = ctx.Parent<Category>();
            return c.ParentId is { } p ? await ctx.DataLoader<CategoryByIdDataLoader>().LoadAsync(p, ctx.RequestAborted) : null;
        });
    }
}

public sealed class TransactionObjectType : ObjectType<Transaction>
{
    protected override void Configure(IObjectTypeDescriptor<Transaction> d)
    {
        d.Name("Transaction");
        d.BindFieldsExplicitly();
        d.Field(t => t.Id);
        d.Field(t => t.Type);
        d.Field(t => t.Status);
        d.Field(t => t.Description);
        d.Field(t => t.Notes);
        d.Field(t => t.Currency);
        d.Field(t => t.Amount).Type<NonNullType<DecimalStringType>>();
        d.Field(t => t.ReversedAmount).Type<NonNullType<DecimalStringType>>();
        d.Field("netAmount").Type<NonNullType<DecimalStringType>>().Description("valor − estornado (R)").Resolve(ctx => ctx.Parent<Transaction>().Amount - ctx.Parent<Transaction>().ReversedAmount);
        d.Field(t => t.CompetenceDate);
        d.Field(t => t.DueDate);
        d.Field(t => t.SettlementDate);
        d.Field(t => t.CancelReason);
        d.Field(t => t.OccurrenceIndex);
        d.Field(t => t.IsSeriesException);
        d.Field(t => t.Origin);
        d.Field(t => t.Version);
        d.Field(t => t.CreatedAt);
        d.Field(t => t.UpdatedAt);
        d.Field("isOverdue").Type<NonNullType<BooleanType>>().Resolve(ctx =>
        {
            var t = ctx.Parent<Transaction>();
            var rc = ctx.RequestServices.GetRequiredService<RequestContext>();
            var today = ctx.RequestServices.GetRequiredService<WorkspaceClock>().Today(rc.Workspace.TimeZone);
            return t.IsOverdue(today);
        });
        d.Field("account").Type<NonNullType<FinancialAccountType>>().Cost(1).Resolve(async ctx =>
            await ctx.DataLoader<AccountByIdDataLoader>().LoadAsync(ctx.Parent<Transaction>().AccountId, ctx.RequestAborted));
        d.Field("destinationAccount").Type<FinancialAccountType>().Cost(1).Resolve(async ctx =>
            ctx.Parent<Transaction>().DestinationAccountId is { } id ? await ctx.DataLoader<AccountByIdDataLoader>().LoadAsync(id, ctx.RequestAborted) : null);
        d.Field("category").Type<CategoryType>().Cost(1).Resolve(async ctx =>
            ctx.Parent<Transaction>().CategoryId is { } id ? await ctx.DataLoader<CategoryByIdDataLoader>().LoadAsync(id, ctx.RequestAborted) : null);
        d.Field("series").Type<RecurringSeriesType>().Cost(1).Resolve(async ctx =>
            ctx.Parent<Transaction>().SeriesId is { } id ? await ctx.DataLoader<SeriesByIdDataLoader>().LoadAsync(id, ctx.RequestAborted) : null);
        d.Field("createdBy").Type<NonNullType<ObjectType<Author>>>().Cost(1).Resolve(async ctx =>
        {
            var u = await ctx.DataLoader<UserByIdDataLoader>().LoadAsync(ctx.Parent<Transaction>().CreatedBy, ctx.RequestAborted);
            return new Author(ctx.Parent<Transaction>().CreatedBy, u?.DisplayName ?? "Usuário removido");
        });
        d.Field("entries")
            .Description("Linha do tempo de lançamentos (imutáveis) desta movimentação.")
            .Type<NonNullType<ListType<NonNullType<ObjectType<JournalEntryView>>>>>()
            .Cost(20)
            .Resolve(ctx => ctx.RunAsync<IFinoraDb, List<JournalEntryView>>(async db =>
            {
                var id = ctx.Parent<Transaction>().Id;
                var entries = await db.JournalEntries.AsNoTracking().Where(e => e.TransactionId == id).OrderBy(e => e.CreatedAt).ToListAsync(ctx.RequestAborted);
                var entryIds = entries.Select(e => e.Id).ToList();
                var postings = await db.Postings.AsNoTracking().Where(p => entryIds.Contains(p.JournalEntryId)).ToListAsync(ctx.RequestAborted);
                var ledgerIds = postings.Select(p => p.LedgerAccountId).Distinct().ToList();
                var names = await db.FinancialAccounts.AsNoTracking().Where(a => ledgerIds.Contains(a.LedgerAccountId)).Select(a => new { a.LedgerAccountId, a.Name })
                    .Concat(db.Categories.AsNoTracking().Where(c => ledgerIds.Contains(c.LedgerAccountId)).Select(c => new { c.LedgerAccountId, c.Name }))
                    .ToDictionaryAsync(x => x.LedgerAccountId, x => x.Name, ctx.RequestAborted);
                return entries.Select(e => new JournalEntryView(e.Id, e.Type, e.EffectiveDate, e.CompetenceDate, e.Reason, e.CreatedAt,
                    postings.Where(p => p.JournalEntryId == e.Id).OrderByDescending(p => p.Amount)
                        .Select(p => new PostingView(names.GetValueOrDefault(p.LedgerAccountId, "Saldos iniciais"), p.Amount)).ToList())).ToList();
            }));
    }
}

public sealed record JournalEntryView(Guid Id, Domain.Ledger.JournalEntryType Type, DateOnly EffectiveDate, DateOnly CompetenceDate, string? Reason, DateTimeOffset CreatedAt, IReadOnlyList<PostingView> Postings);

/// <summary>Debit is positive, credit negative (double entry).</summary>
public sealed record PostingView(string Target, decimal Amount);

/// <summary>Author without e-mail (NFR-SEC privacy; e-mails only via members list for admins).</summary>
public sealed record Author(Guid Id, string DisplayName);

public sealed class RecurringSeriesType : ObjectType<RecurringSeries>
{
    protected override void Configure(IObjectTypeDescriptor<RecurringSeries> d)
    {
        d.Name("RecurringSeries");
        d.BindFieldsExplicitly();
        d.Field(s => s.Id);
        d.Field(s => s.Type);
        d.Field(s => s.Description);
        d.Field(s => s.Amount).Type<NonNullType<DecimalStringType>>();
        d.Field(s => s.Currency);
        d.Field(s => s.Frequency);
        d.Field(s => s.Interval);
        d.Field(s => s.StartDate);
        d.Field(s => s.EndType);
        d.Field(s => s.UntilDate);
        d.Field(s => s.OccurrenceCount);
        d.Field(s => s.Status);
        d.Field(s => s.Version);
        d.Field("account").Type<NonNullType<FinancialAccountType>>().Cost(1).Resolve(async ctx =>
            await ctx.DataLoader<AccountByIdDataLoader>().LoadAsync(ctx.Parent<RecurringSeries>().AccountId, ctx.RequestAborted));
        d.Field("category").Type<NonNullType<CategoryType>>().Cost(1).Resolve(async ctx =>
            await ctx.DataLoader<CategoryByIdDataLoader>().LoadAsync(ctx.Parent<RecurringSeries>().CategoryId, ctx.RequestAborted));
    }
}

public sealed class MembershipViewType : ObjectType<MembershipView>
{
    protected override void Configure(IObjectTypeDescriptor<MembershipView> d)
    {
        d.Name("WorkspaceMembership");
        d.Field(x => x.WorkspaceId);
    }
}

public sealed class MemberViewType : ObjectType<MemberView>
{
    protected override void Configure(IObjectTypeDescriptor<MemberView> d)
    {
        d.Name("WorkspaceMember");
        d.Field(x => x.MembershipId);
        d.Field(x => x.UserId);
    }
}

// ---- Reports: decimals as Decimal scalar ----

public sealed class ResultTotalsType : ObjectType<ResultTotals>
{
    protected override void Configure(IObjectTypeDescriptor<ResultTotals> d)
    {
        d.Field(x => x.Income).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Expenses).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Result).Type<NonNullType<DecimalStringType>>();
    }
}

public sealed class MonthPointType : ObjectType<MonthPoint>
{
    protected override void Configure(IObjectTypeDescriptor<MonthPoint> d)
    {
        d.Field(x => x.Income).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Expenses).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Result).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.ClosingBalance).Type<NonNullType<DecimalStringType>>();
    }
}

public sealed class CategoryShareType : ObjectType<CategoryShare>
{
    protected override void Configure(IObjectTypeDescriptor<CategoryShare> d)
    {
        d.Field(x => x.CategoryId);
        d.Field(x => x.ParentId);
        d.Field(x => x.Amount).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Percentage).Type<DecimalStringType>();
    }
}

public sealed class CashFlowBucketType : ObjectType<CashFlowBucket>
{
    protected override void Configure(IObjectTypeDescriptor<CashFlowBucket> d)
    {
        d.Field(x => x.OpeningBalance).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Inflows).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Outflows).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.ClosingBalance).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.ProjectedInflows).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.ProjectedOutflows).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.ProjectedClosingBalance).Type<NonNullType<DecimalStringType>>();
    }
}

public sealed class MetricComparisonType : ObjectType<MetricComparison>
{
    protected override void Configure(IObjectTypeDescriptor<MetricComparison> d)
    {
        d.Field(x => x.A).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.B).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Delta).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.DeltaPercent).Type<DecimalStringType>();
    }
}

public sealed class CategoryComparisonType : ObjectType<CategoryComparison>
{
    protected override void Configure(IObjectTypeDescriptor<CategoryComparison> d) =>
        d.Field(x => x.CategoryId);
}

public sealed class OpenItemsType : ObjectType<OpenItems>
{
    protected override void Configure(IObjectTypeDescriptor<OpenItems> d)
    {
        d.Field(x => x.PayableTotal).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.OverduePayableTotal).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.ReceivableTotal).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.OverdueReceivableTotal).Type<NonNullType<DecimalStringType>>();
    }
}

public sealed class ConsolidatedBalanceType : ObjectType<ConsolidatedBalance>
{
    protected override void Configure(IObjectTypeDescriptor<ConsolidatedBalance> d)
    {
        d.Field(x => x.Total).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Assets).Type<NonNullType<DecimalStringType>>();
        d.Field(x => x.Liabilities).Type<NonNullType<DecimalStringType>>();
    }
}

public sealed class AccountBalanceLineType : ObjectType<AccountBalanceLine>
{
    protected override void Configure(IObjectTypeDescriptor<AccountBalanceLine> d)
    {
        d.Field(x => x.AccountId);
        d.Field(x => x.Balance).Type<NonNullType<DecimalStringType>>();
    }
}

public sealed class DashboardSummaryType : ObjectType<DashboardSummary>
{
    protected override void Configure(IObjectTypeDescriptor<DashboardSummary> d) =>
        d.Field(x => x.ProjectedMonthEndBalance).Type<NonNullType<DecimalStringType>>();
}

public sealed class FinancialReportType : ObjectType<FinancialReport>
{
    protected override void Configure(IObjectTypeDescriptor<FinancialReport> d) =>
        d.Ignore(x => x.Filter);
}
