using System.Globalization;
using Finora.Domain.Common;

namespace Finora.Domain.Monetary;

/// <summary>ISO 4217 currency with its minor units (BR-011-03). Closed catalog.</summary>
public sealed record Currency
{
    private static readonly Dictionary<string, Currency> Catalog = new(StringComparer.Ordinal)
    {
        ["BRL"] = new("BRL", 2),
        ["USD"] = new("USD", 2),
        ["EUR"] = new("EUR", 2),
        ["JPY"] = new("JPY", 0),
        ["BHD"] = new("BHD", 3),
    };

    private Currency(string code, int minorUnits)
    {
        Code = code;
        MinorUnits = minorUnits;
    }

    public static Currency BRL => Catalog["BRL"];

    public string Code { get; }

    public int MinorUnits { get; }

    /// <summary>Smallest representable amount, e.g. 0.01 for BRL.</summary>
    public decimal MinorUnit => MinorUnits switch
    {
        0 => 1m,
        2 => 0.01m,
        3 => 0.001m,
        _ => throw new InvalidOperationException(),
    };

    public static Currency FromCode(string code)
    {
        if (code is null || !Catalog.TryGetValue(code.Trim().ToUpperInvariant(), out var c))
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Moeda não suportada.", "currency");
        }

        return c;
    }

    public static bool IsSupported(string code) => Catalog.ContainsKey(code);

    public override string ToString() => Code;
}

/// <summary>
/// Immutable monetary value (BR-011-01). Never built from floating point (NFR-FIN-01).
/// Arithmetic is exact; no implicit rounding (BR-011-10).
/// </summary>
public readonly record struct Money
{
    /// <summary>Maximum absolute amount accepted for a single value (BR-011-05).</summary>
    public const decimal MaxAbsolute = 999_999_999_999.99m;

    public Money(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (DecimalScale(amount) > currency.MinorUnits && decimal.Round(amount, currency.MinorUnits) != amount)
        {
            throw new ValidationException(ErrorCodes.InvalidMoneyScale, $"O valor aceita no máximo {currency.MinorUnits} casas decimais.", "amount");
        }

        // Normalize scale so 10.500 and 10.50 are equal representations.
        Amount = decimal.Round(amount, currency.MinorUnits);
        Currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency { get; }

    public bool IsZero => Amount == 0m;

    public bool IsPositive => Amount > 0m;

    public bool IsNegative => Amount < 0m;

    public static Money Zero(Currency currency) => new(0m, currency);

    /// <summary>Parses the transport representation (BR-011-08): digits, optional '-', optional '.' fraction.</summary>
    public static Money Parse(string value, Currency currency, string field = "amount")
    {
        if (!TryParseDecimal(value, out var d))
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Valor monetário inválido.", field);
        }

        try
        {
            return new Money(d, currency);
        }
        catch (ValidationException ex)
        {
            throw new ValidationException(ex.Code, ex.Message, field);
        }
    }

    public static bool TryParseDecimal(string? value, out decimal result)
    {
        result = 0;
        if (string.IsNullOrEmpty(value) || value.Length > 22)
        {
            return false;
        }

        var span = value.AsSpan();
        var i = span[0] == '-' ? 1 : 0;
        var intDigits = 0;
        while (i < span.Length && char.IsAsciiDigit(span[i]))
        {
            i++;
            intDigits++;
        }

        if (intDigits is 0 or > 15)
        {
            return false;
        }

        if (i < span.Length)
        {
            if (span[i] != '.')
            {
                return false;
            }

            i++;
            var frac = 0;
            while (i < span.Length && char.IsAsciiDigit(span[i]))
            {
                i++;
                frac++;
            }

            if (frac is 0 or > 4 || i != span.Length)
            {
                return false;
            }
        }

        return decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result);
    }

    /// <summary>Validates a user-entered amount for a transaction: 0.01 ≤ amount ≤ max (BR-011-05).</summary>
    public Money EnsurePositiveInRange(string field = "amount")
    {
        if (Amount < Currency.MinorUnit || Amount > MaxAbsolute)
        {
            throw new ValidationException(ErrorCodes.AmountOutOfRange, "Valor fora da faixa permitida.", field);
        }

        return this;
    }

    public Money EnsureAbsoluteInRange(string field = "amount")
    {
        if (Math.Abs(Amount) > MaxAbsolute)
        {
            throw new ValidationException(ErrorCodes.AmountOutOfRange, "Valor fora da faixa permitida.", field);
        }

        return this;
    }

    public static Money operator +(Money a, Money b)
    {
        EnsureSameCurrency(a, b);
        return new Money(a.Amount + b.Amount, a.Currency);
    }

    public static Money operator -(Money a, Money b)
    {
        EnsureSameCurrency(a, b);
        return new Money(a.Amount - b.Amount, a.Currency);
    }

    public static Money operator -(Money a) => new(-a.Amount, a.Currency);

    public static Money Add(Money a, Money b) => a + b;

    public static Money Subtract(Money a, Money b) => a - b;

    public static Money Negate(Money a) => -a;

    /// <summary>Invariant transport string, e.g. "1234.50" (BR-011-08).</summary>
    public string ToTransportString() => Amount.ToString("F" + Currency.MinorUnits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    public override string ToString() => $"{ToTransportString()} {Currency.Code}";

    private static void EnsureSameCurrency(Money a, Money b)
    {
        if (a.Currency != b.Currency)
        {
            throw new ValidationException(ErrorCodes.CurrencyMismatch, "Operação entre moedas diferentes não é permitida.");
        }
    }

    private static int DecimalScale(decimal d) => (decimal.GetBits(d)[3] >> 16) & 0xFF;
}
