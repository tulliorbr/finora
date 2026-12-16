using Finora.Application.Common;
using Finora.Application.Imports;
using HotChocolate.Resolvers;
using HotChocolate.Types.Pagination;

namespace Finora.Api.GraphQL;

public sealed record ImportRowChangeInput(Guid RowId, bool? Include, Guid? CategoryId);

public sealed record ImportMappingInput(
    int DateColumn,
    string DateFormat,
    int? AmountColumn,
    int? CreditColumn,
    int? DebitColumn,
    string DecimalSeparator,
    string? ThousandsSeparator,
    IReadOnlyList<int> DescriptionColumns,
    int? ExternalIdColumn,
    bool InvertSign = false,
    int SkipRows = 0,
    bool HasHeader = true)
{
    public ImportMapping ToMapping() => new()
    {
        DateColumn = DateColumn,
        DateFormat = DateFormat,
        AmountColumn = AmountColumn,
        CreditColumn = CreditColumn,
        DebitColumn = DebitColumn,
        DecimalSeparator = DecimalSeparator.Length == 1 ? DecimalSeparator[0] : throw new Domain.Common.ValidationException(Domain.Common.ErrorCodes.InvalidMapping, "Separador decimal inválido.", "decimalSeparator"),
        ThousandsSeparator = string.IsNullOrEmpty(ThousandsSeparator) ? null : ThousandsSeparator[0],
        DescriptionColumns = DescriptionColumns,
        ExternalIdColumn = ExternalIdColumn,
        InvertSign = InvertSign,
        SkipRows = SkipRows,
        HasHeader = HasHeader,
    };
}

public sealed class ImportBatchType : ObjectType<ImportBatch>
{
    protected override void Configure(IObjectTypeDescriptor<ImportBatch> d)
    {
        d.Name("ImportBatch");
        d.BindFieldsExplicitly();
        d.Field(b => b.Id);
        d.Field(b => b.Status);
        d.Field(b => b.FileName);
        d.Field(b => b.RowCount);
        d.Field(b => b.ImportedCount);
        d.Field(b => b.Error);
        d.Field(b => b.CreatedAt);
        d.Field(b => b.ExpiresAt);
        d.Field(b => b.CompletedAt);
        d.Field(b => b.Version);
        d.Field("account").Type<NonNullType<FinancialAccountType>>().Cost(1).Resolve(async ctx =>
            await ctx.DataLoader<AccountByIdDataLoader>().LoadAsync(ctx.Parent<ImportBatch>().AccountId, ctx.RequestAborted));
        d.Field("detected").Type<ObjectType<ImportDetectionView>>().Resolve(ctx =>
        {
            var b = ctx.Parent<ImportBatch>();
            if (b.Detected is null)
            {
                return null;
            }

            var det = ImportService.Detection(b);
            var sample = b.Sample is null ? [] : System.Text.Json.JsonSerializer.Deserialize<List<List<string>>>(b.Sample) ?? [];
            return new ImportDetectionView(det.Encoding, det.Separator.ToString(), det.HasHeader, det.Header, det.ColumnCount, sample);
        });
        d.Field("mapping").Type<ObjectType<ImportMappingView>>().Resolve(ctx =>
        {
            var m = ImportService.Mapping(ctx.Parent<ImportBatch>());
            return m is null ? null : new ImportMappingView(m.DateColumn, m.DateFormat, m.AmountColumn, m.CreditColumn, m.DebitColumn, m.DecimalSeparator.ToString(), m.ThousandsSeparator?.ToString(), m.DescriptionColumns, m.ExternalIdColumn, m.InvertSign, m.SkipRows, m.HasHeader);
        });
        d.Field("summary").Type<NonNullType<ObjectType<ImportSummary>>>().Cost(10).Resolve(ctx =>
            ctx.RunAsync<ImportService, ImportSummary>(s => s.SummaryAsync(ctx.Parent<ImportBatch>(), ctx.RequestAborted)));
        d.Field("rows")
            .Argument("classification", a => a.Type<ListType<NonNullType<EnumType<ImportRowClassification>>>>())
            .Argument("first", a => a.Type<IntType>())
            .Argument("after", a => a.Type<StringType>())
            .Type<NonNullType<ObjectType<ImportRowPage>>>()
            .Cost(20)
            .Resolve(async ctx =>
            {
                var b = ctx.Parent<ImportBatch>();
                var classes = ctx.ArgumentValue<IReadOnlyList<ImportRowClassification>?>("classification");
                var all = await ctx.RunAsync<ImportService, IReadOnlyList<ImportRow>>(s => s.RowsAsync(b.Id, classes, ctx.RequestAborted));
                var page = OffsetCursor.Slice(all, new PageRequest(ctx.ArgumentValue<int?>("first"), ctx.ArgumentValue<string?>("after"), null, null));
                return new ImportRowPage(page.Items.Select(i => i.Node).ToList(), new PageInfoResult(page.HasNextPage, page.HasPreviousPage, page.StartCursor, page.EndCursor), all.Count);
            });
    }
}

public sealed record ImportDetectionView(string Encoding, string Separator, bool HasHeader, IReadOnlyList<string> Header, int ColumnCount, IReadOnlyList<List<string>> Sample);

public sealed record ImportMappingView(int DateColumn, string DateFormat, int? AmountColumn, int? CreditColumn, int? DebitColumn, string DecimalSeparator, string? ThousandsSeparator, IReadOnlyList<int> DescriptionColumns, int? ExternalIdColumn, bool InvertSign, int SkipRows, bool HasHeader);

public sealed record ImportRowPage(IReadOnlyList<ImportRow> Nodes, PageInfoResult PageInfo, int TotalCount);

public sealed class ImportRowType : ObjectType<ImportRow>
{
    protected override void Configure(IObjectTypeDescriptor<ImportRow> d)
    {
        d.BindFieldsExplicitly();
        d.Field(r => r.Id);
        d.Field(r => r.LineNumber);
        d.Field(r => r.Date);
        d.Field(r => r.Amount);
        d.Field(r => r.Description);
        d.Field(r => r.ExternalId);
        d.Field(r => r.Classification);
        d.Field(r => r.Include);
        d.Field(r => r.Error);
        d.Field(r => r.CategoryId);
        d.Field(r => r.MatchedTransactionId);
        d.Field("category").Type<CategoryType>().Cost(1).Resolve(async ctx =>
            ctx.Parent<ImportRow>().CategoryId is { } id ? await ctx.DataLoader<CategoryByIdDataLoader>().LoadAsync(id, ctx.RequestAborted) : null);
    }
}

[ExtendObjectType<Query>]
public sealed class ImportQueries
{
    [GraphQLType<ImportBatchType>]
    public Task<ImportBatch?> GetImport(IResolverContext context, Guid id) =>
        context.RunAsync<ImportService, ImportBatch?>(s => s.FindAsync(id, context.RequestAborted));

    [UsePaging(typeof(ImportBatchType), ConnectionName = "ImportBatches")]
    public Task<Connection<ImportBatch>> GetImports(IResolverContext context) =>
        context.RunAsync<ImportService, Connection<ImportBatch>>(async s =>
            OffsetCursor.Slice(await s.ListAsync(context.RequestAborted), Paging.From(context)).ToConnection());
}

[ExtendObjectType<Mutation>]
public sealed class ImportMutations
{
    [DomainErrors]
    [GraphQLType<NonNullType<ImportBatchType>>]
    public Task<ImportBatch> SetImportMapping([Service] ImportService s, Guid importId, int expectedVersion, ImportMappingInput mapping, bool saveProfile, CancellationToken ct) =>
        s.SetMappingAsync(importId, expectedVersion, mapping.ToMapping(), saveProfile, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<ImportBatchType>>]
    public Task<ImportBatch> UpdateImportRows([Service] ImportService s, Guid importId, int expectedVersion, IReadOnlyList<ImportRowChangeInput> rows, CancellationToken ct) =>
        s.UpdateRowsAsync(importId, expectedVersion, rows.Select(r => new ImportRowChange(r.RowId, r.Include, r.CategoryId)).ToList(), ct);

    [DomainErrors]
    [GraphQLType<NonNullType<ImportBatchType>>]
    public async Task<ImportBatch> ConfirmImport([Service] ImportService s, Guid importId, Guid idempotencyKey, int expectedVersion, CancellationToken ct)
    {
        await s.ConfirmAsync(importId, idempotencyKey, expectedVersion, ct);
        return (await s.FindAsync(importId, ct))!;
    }

    [DomainErrors]
    [GraphQLType<NonNullType<ImportBatchType>>]
    public Task<ImportBatch> CancelImport([Service] ImportService s, Guid importId, int expectedVersion, CancellationToken ct) =>
        s.CancelAsync(importId, expectedVersion, ct);
}
