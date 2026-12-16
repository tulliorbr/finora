using System.Globalization;
using Finora.Application.Exports;
using Finora.Application.Reports;
using Finora.Application.Transactions;
using Finora.Domain.Transactions;

namespace Finora.Api.Http;

/// <summary>CSV exports (SPEC-013 §2, SPEC-015 §5). Errors are surfaced by <see cref="ProblemMapping"/>.</summary>
public static class ExportEndpoints
{
    public static void MapExportEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/exports").RequireAuthorization().RequireRateLimiting(RateLimits.Api);

        g.MapGet("/transactions.csv", (HttpContext http, CsvExporter exporter, string? format, string? from, string? to, string? dateField, string? accountIds, string? categoryIds, string? types, string? statuses, string? search) =>
        {
            var filter = new TransactionFilter(
                Types: ParseEnums<TransactionType>(types),
                Statuses: ParseEnums<TransactionStatus>(statuses),
                AccountIds: ParseIds(accountIds),
                CategoryIds: ParseIds(categoryIds),
                DateField: dateField is null ? TransactionDateField.Settlement : ParseEnum<TransactionDateField>(dateField),
                From: ParseDate(from),
                To: ParseDate(to),
                Search: search);
            var f = ParseFormat(format);
            return Stream(http, f, CsvExporter.FileName("movimentacoes", filter.From, filter.To), w => exporter.TransactionsAsync(w, f, filter, http.RequestAborted));
        });

        g.MapGet("/statement.csv", (HttpContext http, CsvExporter exporter, Guid accountId, string from, string to, string? format) =>
        {
            var f = ParseFormat(format);
            var (a, b) = (ParseDate(from)!.Value, ParseDate(to)!.Value);
            return Stream(http, f, CsvExporter.FileName("extrato", a, b), w => exporter.StatementAsync(w, f, accountId, a, b, http.RequestAborted));
        });

        g.MapGet("/report.csv", (HttpContext http, CsvExporter exporter, string from, string to, string? regime, string? accountIds, string? categoryIds, string? format) =>
        {
            var f = ParseFormat(format);
            var filter = new ReportFilter(ParseDate(from)!.Value, ParseDate(to)!.Value, regime is null ? ReportRegime.Cash : ParseEnum<ReportRegime>(regime), ParseIds(accountIds), ParseIds(categoryIds));
            return Stream(http, f, CsvExporter.FileName("relatorio", filter.From, filter.To), w => exporter.ReportAsync(w, f, filter, http.RequestAborted));
        });
    }

    /// <summary>
    /// Streams the CSV straight to the response body (BR-015-23, NFR-PERF-07). Exporters validate before writing,
    /// so a validation error leaves the response unstarted and the exception handler can still answer 422.
    /// The writer is deliberately not disposed on failure: disposing flushes the encoding preamble (BOM), which
    /// would start the response and turn a 422 into a truncated 200.
    /// </summary>
    private static async Task<IResult> Stream(HttpContext http, CsvFormat format, string fileName, Func<TextWriter, Task> write)
    {
        http.Response.ContentType = "text/csv; charset=utf-8";
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.ContentDisposition = new System.Net.Mime.ContentDisposition { FileName = fileName, DispositionType = "attachment" }.ToString();
        var writer = new StreamWriter(http.Response.Body, CsvWriter.EncodingFor(format), bufferSize: 16 * 1024, leaveOpen: true);
        await write(writer);
        await writer.FlushAsync(http.RequestAborted);
        await writer.DisposeAsync();
        return Results.Empty;
    }

    private static CsvFormat ParseFormat(string? format) => format?.ToLowerInvariant() switch
    {
        null or "" or "excel-br" => CsvFormat.ExcelBr,
        "standard" => CsvFormat.Standard,
        _ => throw new Domain.Common.ValidationException(Domain.Common.ErrorCodes.InvalidValue, "Formato inválido: use excel-br ou standard.", "format"),
    };

    private static DateOnly? ParseDate(string? s) =>
        string.IsNullOrEmpty(s) ? null
        : DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
        : throw new Domain.Common.ValidationException(Domain.Common.ErrorCodes.InvalidValue, "Data inválida (use AAAA-MM-DD).", "date");

    private static List<Guid>? ParseIds(string? csv) =>
        string.IsNullOrWhiteSpace(csv) ? null
        : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => Guid.TryParse(x, out var g) ? g : throw new Domain.Common.ValidationException(Domain.Common.ErrorCodes.InvalidValue, "Identificador inválido.", "ids"))
            .ToList();

    private static List<T>? ParseEnums<T>(string? csv)
        where T : struct, Enum =>
        string.IsNullOrWhiteSpace(csv) ? null : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(ParseEnum<T>).ToList();

    private static T ParseEnum<T>(string s)
        where T : struct, Enum =>
        Enum.TryParse<T>(s.Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true, out var v)
            ? v
            : throw new Domain.Common.ValidationException(Domain.Common.ErrorCodes.InvalidValue, $"Valor inválido: {s}.", typeof(T).Name);
}
