namespace Finora.Domain.Common;

internal static class Guard
{
    public static string Text(string? value, string field, int min, int max)
    {
        var v = (value ?? string.Empty).Trim();
        if (v.Length < min || v.Length > max)
        {
            throw new ValidationException(ErrorCodes.InvalidLength, $"O campo deve ter entre {min} e {max} caracteres.", field);
        }

        return v;
    }

    public static string? OptionalText(string? value, string field, int max)
    {
        if (value is null)
        {
            return null;
        }

        var v = value.Trim();
        if (v.Length > max)
        {
            throw new ValidationException(ErrorCodes.InvalidLength, $"O campo deve ter no máximo {max} caracteres.", field);
        }

        return v.Length == 0 ? null : v;
    }

    public static string? Color(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var v = value.Trim();
        if (v.Length != 7 || v[0] != '#' || !v.Skip(1).All(Uri.IsHexDigit))
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Cor deve estar no formato #RRGGBB.", field);
        }

        return v.ToUpperInvariant();
    }
}

/// <summary>Business-date helpers (BR-011-41..43).</summary>
public static class BusinessDate
{
    public static readonly DateOnly Min = new(2000, 1, 1);
    public static readonly DateOnly Max = new(2100, 12, 31);

    public static DateOnly InRange(DateOnly date, string field)
    {
        if (date < Min || date > Max)
        {
            throw new ValidationException(ErrorCodes.DateOutOfRange, "Data fora do intervalo permitido (2000-01-01 a 2100-12-31).", field);
        }

        return date;
    }

    /// <summary>Effective dates (settlement, reversal, opening) cannot be after today in the workspace time zone (BR-011-42).</summary>
    public static DateOnly NotFuture(DateOnly date, DateOnly today, string field)
    {
        InRange(date, field);
        if (date > today)
        {
            throw new ValidationException(ErrorCodes.DateInFuture, "A data não pode ser posterior a hoje.", field);
        }

        return date;
    }
}

/// <summary>Normalizes names for case/accent-insensitive uniqueness (BR-007-01, BR-008-03).</summary>
public static class NameKey
{
    public static string From(string name)
    {
        var normalized = name.Trim().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(normalized.Length);
        var lastSpace = false;
        foreach (var c in normalized)
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (!lastSpace)
                {
                    sb.Append(' ');
                }

                lastSpace = true;
                continue;
            }

            lastSpace = false;
            sb.Append(char.ToUpperInvariant(c));
        }

        return sb.ToString().Normalize(System.Text.NormalizationForm.FormC);
    }
}

public static class Ids
{
    public static Guid New() => Guid.CreateVersion7();
}
