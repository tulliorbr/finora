using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Finora.Domain.Common;

namespace Finora.Application.Imports;

public sealed record ImportDetection(string Encoding, char Separator, bool HasHeader, IReadOnlyList<string> Header, int ColumnCount);

/// <summary>Column mapping chosen by the user (BR-014-10).</summary>
public sealed record ImportMapping
{
    public int DateColumn { get; init; }

    public string DateFormat { get; init; } = "dd/MM/yyyy";

    public int? AmountColumn { get; init; }

    public int? CreditColumn { get; init; }

    public int? DebitColumn { get; init; }

    public char DecimalSeparator { get; init; } = ',';

    /// <summary>'.', ',', ' ' or null for none.</summary>
    public char? ThousandsSeparator { get; init; } = '.';

    public IReadOnlyList<int> DescriptionColumns { get; init; } = [];

    public int? ExternalIdColumn { get; init; }

    public bool InvertSign { get; init; }

    public int SkipRows { get; init; }

    public bool HasHeader { get; init; } = true;

    public char? Separator { get; init; }

    public string? Encoding { get; init; }

    [JsonIgnore]
    public static readonly string[] AllowedDateFormats = ["dd/MM/yyyy", "yyyy-MM-dd", "dd/MM/yy", "MM/dd/yyyy"];

    public void Validate(int columnCount)
    {
        void Col(int? c, string field)
        {
            if (c is { } v && (v < 0 || v >= columnCount))
            {
                throw new ValidationException(ErrorCodes.InvalidMapping, $"Coluna inexistente: {v + 1}.", field);
            }
        }

        Col(DateColumn, "dateColumn");
        Col(AmountColumn, "amountColumn");
        Col(CreditColumn, "creditColumn");
        Col(DebitColumn, "debitColumn");
        Col(ExternalIdColumn, "externalIdColumn");
        foreach (var d in DescriptionColumns)
        {
            Col(d, "descriptionColumns");
        }

        if (!AllowedDateFormats.Contains(DateFormat))
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Formato de data não suportado.", "dateFormat");
        }

        if (AmountColumn is null == (CreditColumn is null && DebitColumn is null))
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Informe a coluna de valor OU as colunas de crédito/débito.", "amountColumn");
        }

        if (DescriptionColumns.Count is < 1 or > 3)
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Selecione de 1 a 3 colunas de descrição.", "descriptionColumns");
        }

        if (DecimalSeparator is not (',' or '.') || ThousandsSeparator == DecimalSeparator || ThousandsSeparator is not (null or '.' or ',' or ' '))
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Separadores decimal/milhar inválidos.", "decimalSeparator");
        }

        if (SkipRows is < 0 or > 50)
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "skipRows deve estar entre 0 e 50.", "skipRows");
        }
    }
}

public sealed record ParsedLine(DateOnly Date, decimal Amount, string Description, string? ExternalId, bool Truncated);

/// <summary>CSV detection and RFC 4180 parsing (BR-014-03/04) — pure, no I/O.</summary>
public static class CsvParsing
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public const int MaxRows = 20_000;
    private static readonly char[] Separators = [';', ',', '\t', '|'];

    static CsvParsing() => System.Text.Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static (string Text, string EncodingName) Decode(byte[] bytes, string? forced = null)
    {
        if (forced is not null)
        {
            var enc = forced.Equals("windows-1252", StringComparison.OrdinalIgnoreCase) ? System.Text.Encoding.GetEncoding(1252) : System.Text.Encoding.UTF8;
            return (StripBom(enc.GetString(bytes)), enc.WebName);
        }

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return (System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), "utf-8");
        }

        try
        {
            var strict = new UTF8Encoding(false, throwOnInvalidBytes: true);
            return (strict.GetString(bytes), "utf-8");
        }
        catch (DecoderFallbackException)
        {
            // Invalid UTF-8 → legacy Brazilian bank exports are Windows-1252 (superset of Latin-1 for printable chars).
            return (System.Text.Encoding.GetEncoding(1252).GetString(bytes), "windows-1252");
        }
    }

    private static string StripBom(string s) => s.Length > 0 && s[0] == '﻿' ? s[1..] : s;

    public static char DetectSeparator(string text)
    {
        var lines = text.Split('\n', 51).Take(50).Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        var best = ';';
        var bestScore = -1.0;
        foreach (var sep in Separators)
        {
            var counts = lines.Select(l => Parse(l, sep).FirstOrDefault()?.Length ?? 0).Where(c => c > 1).ToList();
            if (counts.Count == 0)
            {
                continue;
            }

            var mode = counts.GroupBy(c => c).OrderByDescending(g => g.Count()).First();
            var score = (double)mode.Count() / lines.Count * 100 + mode.Key; // consistency first, then width
            if (score > bestScore)
            {
                bestScore = score;
                best = sep;
            }
        }

        return best;
    }

    /// <summary>RFC 4180: quoted fields, escaped quotes, newlines inside quotes; tolerant of CRLF/LF.</summary>
    public static List<string[]> Parse(string text, char separator)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"' && field.Length == 0)
            {
                inQuotes = true;
            }
            else if (c == separator)
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                row.Add(field.ToString());
                field.Clear();
                if (!(row.Count == 1 && row[0].Length == 0))
                {
                    rows.Add([.. row]);
                }

                row.Clear();
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add([.. row]);
        }

        return rows;
    }

    /// <summary>Header heuristic: first row has no parseable date nor number in any cell.</summary>
    public static bool LooksLikeHeader(string[] first) =>
        first.All(c => !TryParseAnyDate(c.Trim(), out _) && !decimal.TryParse(c.Trim().Replace(".", string.Empty, StringComparison.Ordinal).Replace(",", ".", StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out _));

    public static ImportDetection Detect(byte[] bytes)
    {
        var (text, enc) = Decode(bytes);
        var sep = DetectSeparator(text);
        var rows = Parse(text, sep);
        var first = rows.FirstOrDefault(r => !IsComment(r)) ?? [];
        var header = LooksLikeHeader(first);
        var width = rows.Count == 0 ? 0 : rows.GroupBy(r => r.Length).OrderByDescending(g => g.Count()).First().Key;
        return new ImportDetection(enc, sep, header, header ? first.Select(h => h.Trim()).ToList() : Enumerable.Range(1, width).Select(i => $"Coluna {i}").ToList(), width);
    }

    /// <summary>Lines starting with '#' are comments (simulated fixtures carry "# DADOS SIMULADOS").</summary>
    public static bool IsComment(string[] row) => row.Length > 0 && row[0].TrimStart().StartsWith('#');

    public static string HeaderSignature(IReadOnlyList<string> header) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join('|', header.Select(h => NameKey.From(h)))))).ToLowerInvariant()[..32];

    /// <summary>Data rows after skipRows/comments/header.</summary>
    public static IEnumerable<(int LineNumber, string[] Cells)> DataRows(List<string[]> rows, ImportMapping m)
    {
        var skipped = 0;
        var headerSeen = !m.HasHeader;
        for (var i = 0; i < rows.Count; i++)
        {
            if (IsComment(rows[i]))
            {
                continue;
            }

            if (skipped < m.SkipRows)
            {
                skipped++;
                continue;
            }

            if (!headerSeen)
            {
                headerSeen = true;
                continue;
            }

            yield return (i + 1, rows[i]);
        }
    }

    /// <summary>Applies the mapping to one row (BR-014-20/21). Throws <see cref="ValidationException"/> with a pt-BR reason.</summary>
    public static ParsedLine ParseRow(string[] cells, ImportMapping m, DateOnly today)
    {
        string Cell(int idx) => idx < cells.Length ? cells[idx].Trim() : string.Empty;

        var dateText = Cell(m.DateColumn);
        if (!DateOnly.TryParseExact(dateText, m.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw new ValidationException(ErrorCodes.InvalidValue, $"Data inválida: \"{dateText}\".", "date");
        }

        date = BusinessDate.NotFuture(BusinessDate.InRange(date, "date"), today, "date");

        decimal amount;
        if (m.AmountColumn is { } ac)
        {
            amount = ParseAmount(Cell(ac), m);
        }
        else
        {
            var credit = m.CreditColumn is { } cc && Cell(cc).Length > 0 ? Math.Abs(ParseAmount(Cell(cc), m)) : 0m;
            var debit = m.DebitColumn is { } dc && Cell(dc).Length > 0 ? Math.Abs(ParseAmount(Cell(dc), m)) : 0m;
            amount = credit - debit;
        }

        if (m.InvertSign)
        {
            amount = -amount;
        }

        if (amount == 0m)
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Valor zero.", "amount");
        }

        if (decimal.Round(amount, 2) != amount)
        {
            throw new ValidationException(ErrorCodes.InvalidMoneyScale, "Valor com mais de 2 casas decimais.", "amount");
        }

        new Domain.Monetary.Money(Math.Abs(amount), Domain.Monetary.Currency.BRL).EnsurePositiveInRange("amount");

        var description = string.Join(" - ", m.DescriptionColumns.Select(Cell).Where(s => s.Length > 0));
        if (description.Length == 0)
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Descrição vazia.", "description");
        }

        var truncated = description.Length > 200;
        if (truncated)
        {
            description = description[..200];
        }

        var externalId = m.ExternalIdColumn is { } ec && Cell(ec).Length > 0 ? Cell(ec)[..Math.Min(100, Cell(ec).Length)] : null;
        return new ParsedLine(date, amount, description, externalId, truncated);
    }

    public static decimal ParseAmount(string raw, ImportMapping m)
    {
        var s = raw.Replace("R$", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
        var negative = false;
        if (s.StartsWith('(') && s.EndsWith(')'))
        {
            negative = true;
            s = s[1..^1];
        }

        if (s.EndsWith('-'))
        {
            negative = true;
            s = s[..^1];
        }

        if (m.ThousandsSeparator is { } ts)
        {
            s = s.Replace(ts.ToString(), string.Empty, StringComparison.Ordinal);
        }

        s = s.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (m.DecimalSeparator == ',')
        {
            s = s.Replace(',', '.');
        }

        if (!decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v))
        {
            throw new ValidationException(ErrorCodes.InvalidValue, $"Valor inválido: \"{raw}\".", "amount");
        }

        return negative ? -Math.Abs(v) : v;
    }

    /// <summary>BR-014-30: normalized description without typical sequence digits (e.g. "*1234", "PARC 02/10").</summary>
    public static string NormalizeDescription(string description)
    {
        var key = NameKey.From(description);
        key = System.Text.RegularExpressions.Regex.Replace(key, @"\*\d+|\b\d{2}/\d{2}\b|\b\d{4,}\b", string.Empty);
        return System.Text.RegularExpressions.Regex.Replace(key, @"\s+", " ").Trim();
    }

    public static string Fingerprint(Guid accountId, DateOnly date, decimal signedAmount, string descNorm) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            $"{accountId:N}|{date:yyyy-MM-dd}|{signedAmount.ToString("0.00", CultureInfo.InvariantCulture)}|{descNorm}"))).ToLowerInvariant();

    private static bool TryParseAnyDate(string s, out DateOnly d)
    {
        foreach (var f in ImportMapping.AllowedDateFormats)
        {
            if (DateOnly.TryParseExact(s, f, CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
            {
                return true;
            }
        }

        d = default;
        return false;
    }
}
