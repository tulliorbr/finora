using System.Globalization;
using System.Text;
using Finora.Application.Abstractions;
using Finora.Application.Accounts;
using Finora.Application.Common;
using Finora.Application.Reports;
using Finora.Application.Transactions;
using Finora.Domain.Common;
using Finora.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Exports;

public enum CsvFormat
{
    ExcelBr,
    Standard,
}

/// <summary>Low-level CSV writer implementing BR-015-20/21.</summary>
public sealed class CsvWriter(TextWriter output, CsvFormat format)
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public char Separator => format == CsvFormat.ExcelBr ? ';' : ',';

    public static Encoding EncodingFor(CsvFormat format) => new UTF8Encoding(encoderShouldEmitUTF8Identifier: format == CsvFormat.ExcelBr);

    public async Task RowAsync(params CsvCell[] cells)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < cells.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(Separator);
            }

            sb.Append(Render(cells[i]));
        }

        sb.Append("\r\n");
        await output.WriteAsync(sb.ToString());
    }

    private string Render(CsvCell cell) => cell switch
    {
        { Number: { } n } => format == CsvFormat.ExcelBr ? n.ToString("0.00##", PtBr) : n.ToString("0.00##", CultureInfo.InvariantCulture),
        { Date: { } d } => format == CsvFormat.ExcelBr ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        { Text: { } t } => Quote(Neutralize(t)),
        _ => string.Empty,
    };

    /// <summary>BR-015-21: textual fields starting with a formula trigger get a leading apostrophe.</summary>
    public static string Neutralize(string text) =>
        text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + text : text;

    private string Quote(string text) =>
        text.IndexOfAny([Separator, '"', '\r', '\n']) >= 0 ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : text;
}

public readonly record struct CsvCell(string? Text, decimal? Number, DateOnly? Date)
{
    public static implicit operator CsvCell(string? text) => new(text, null, null);

    public static implicit operator CsvCell(decimal number) => new(null, number, null);

    public static implicit operator CsvCell(DateOnly date) => new(null, null, date);

    public static CsvCell Empty => default;

    public static CsvCell Of(decimal? n) => new(null, n, null);

    public static CsvCell Of(DateOnly? d) => new(null, null, d);
}

/// <summary>BR-015-23: export row limit (configurable so tests can exercise EXPORT_TOO_LARGE).</summary>
public sealed class ExportLimits
{
    public const int DefaultMaxRows = 100_000;

    public int MaxRows { get; init; } = DefaultMaxRows;
}

/// <summary>
/// CSV exports (SPEC-015 §5). All validation (permission, row limit) happens before the first byte is written,
/// so the endpoint can stream straight to the response body (BR-015-23) and still answer 422 on errors.
/// </summary>
public sealed class CsvExporter(IFinoraDb db, RequestContext ctx, TransactionQueries transactions, AccountQueries accounts, ReportService reports, CommandRunner runner, ExportLimits limits)
{
    private int MaxRows => limits.MaxRows;

    public async Task TransactionsAsync(TextWriter output, CsvFormat format, TransactionFilter filter, CancellationToken ct)
    {
        ctx.Require(Domain.Workspaces.Permission.Read);
        var q = await transactions.FilterAsync(filter, ct);
        if (await q.CountAsync(ct) > MaxRows)
        {
            throw new BusinessRuleException(ErrorCodes.ExportTooLarge, $"A exportação excede {MaxRows} linhas; refine os filtros.");
        }

        var names = await db.FinancialAccounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name, ct);
        var cats = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var w = new CsvWriter(output, format);
        await w.RowAsync("id", "tipo", "status", "descricao", "conta", "conta_destino", "categoria", "competencia", "vencimento", "liquidacao", "valor", "valor_estornado", "moeda", "origem");
        await foreach (var t in q.OrderBy(t => t.CompetenceDate).ThenBy(t => t.CreatedAt).AsAsyncEnumerable().WithCancellation(ct))
        {
            await w.RowAsync(
                t.Id.ToString(),
                TypeName(t.Type),
                StatusName(t.Status),
                t.Description,
                names.GetValueOrDefault(t.AccountId),
                t.DestinationAccountId is { } d ? names.GetValueOrDefault(d) : null,
                t.CategoryId is { } c ? cats.GetValueOrDefault(c) : null,
                t.CompetenceDate,
                CsvCell.Of(t.DueDate),
                CsvCell.Of(t.SettlementDate),
                t.Amount,
                t.ReversedAmount,
                t.Currency,
                t.Origin.ToString().ToUpperInvariant());
        }

        await AuditAsync("exportTransactions", ct);
    }

    public async Task StatementAsync(TextWriter output, CsvFormat format, Guid accountId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        ctx.Require(Domain.Workspaces.Permission.Read);
        var account = await accounts.FindAsync(accountId, ct) ?? throw new NotFoundException("FinancialAccount", "accountId");
        var lineCount = await db.Postings.AsNoTracking()
            .CountAsync(p => p.LedgerAccountId == account.LedgerAccountId && p.EffectiveDate >= from && p.EffectiveDate <= to, ct);
        if (lineCount > MaxRows)
        {
            throw new BusinessRuleException(ErrorCodes.ExportTooLarge, $"A exportação excede {MaxRows} linhas; refine o período.");
        }

        var w = new CsvWriter(output, format);
        await w.RowAsync("data", "descricao", "contrapartida", "tipo_lancamento", "valor", "saldo", "moeda");
        string? cursor = null;
        while (true)
        {
            var st = await accounts.StatementAsync(account, from, to, false, new PageRequest(PageRequest.MaxSize, cursor, null, null), ct);
            if (cursor is null)
            {
                await w.RowAsync(from, "Saldo anterior", null, null, CsvCell.Empty, st.Summary.OpeningBalance, account.Currency);
            }

            foreach (var line in st.Lines.Items.Select(i => i.Node))
            {
                await w.RowAsync(line.EffectiveDate, line.Description, line.CounterpartName, line.EntryType.ToString().ToUpperInvariant(), line.Amount, line.RunningBalance, account.Currency);
            }

            if (!st.Lines.HasNextPage)
            {
                break;
            }

            cursor = st.Lines.EndCursor;
        }

        await AuditAsync("exportStatement", ct);
    }

    public async Task ReportAsync(TextWriter output, CsvFormat format, ReportFilter filter, CancellationToken ct)
    {
        ctx.Require(Domain.Workspaces.Permission.Read);
        var report = await reports.FinancialReportAsync(filter, CategoryLevel.Leaf, ct);
        var w = new CsvWriter(output, format);
        await w.RowAsync("secao", "periodo", "categoria", "receitas", "despesas", "resultado", "saldo_final", "percentual", "moeda");
        foreach (var m in report.Monthly)
        {
            var period = $"{m.Year:D4}-{m.Month:D2}";
            await w.RowAsync("MENSAL", period, null, m.Income, m.Expenses, m.Result, m.ClosingBalance, CsvCell.Empty, report.Currency);
        }

        foreach (var c in report.ByCategory.Income.Concat(report.ByCategory.Expenses).Concat(report.ByCategory.NonPositive))
        {
            var isIncome = c.Kind == Domain.Categories.CategoryKind.Income;
            await w.RowAsync("CATEGORIA", null, c.Name, isIncome ? c.Amount : CsvCell.Empty, isIncome ? CsvCell.Empty : c.Amount, CsvCell.Empty, CsvCell.Empty, CsvCell.Of(c.Percentage), report.Currency);
        }

        await AuditAsync("exportReport", ct);
    }

    public static string FileName(string kind, DateOnly? from, DateOnly? to) =>
        $"finora-{kind}-{from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "inicio"}_{to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "hoje"}.csv";

    private Task AuditAsync(string operation, CancellationToken ct) =>
        runner.AuditOnlyAsync(operation, ct);

    private static string TypeName(TransactionType t) => t switch
    {
        TransactionType.Income => "RECEITA",
        TransactionType.Expense => "DESPESA",
        _ => "TRANSFERENCIA",
    };

    private static string StatusName(TransactionStatus s) => s switch
    {
        TransactionStatus.Planned => "PREVISTA",
        TransactionStatus.Settled => "LIQUIDADA",
        TransactionStatus.PartiallyReversed => "ESTORNADA_PARCIAL",
        TransactionStatus.Reversed => "ESTORNADA",
        _ => "CANCELADA",
    };
}
