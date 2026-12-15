using Finora.Domain.Common;
using Finora.Domain.Monetary;
using FsCheck.Fluent;

namespace Finora.Domain.Tests;

public class MoneyTests
{
    [Fact]
    [Trait("AC", "AC-011-01")]
    public void AC_011_01_Rejects_more_decimals_than_currency_minor_units()
    {
        var ex = Assert.Throws<ValidationException>(() => Money.Parse("10.005", Currency.BRL));
        Assert.Equal(ErrorCodes.InvalidMoneyScale, ex.Code);
    }

    [Theory]
    [InlineData("10.500", "10.50")]
    [InlineData("0.1", "0.10")]
    [InlineData("-12", "-12.00")]
    [InlineData("999999999999.99", "999999999999.99")]
    public void Accepts_trailing_zeros_and_normalizes(string input, string expected) =>
        Assert.Equal(expected, Money.Parse(input, Currency.BRL).ToTransportString());

    [Theory]
    [InlineData("1e3")]
    [InlineData("1,50")]
    [InlineData("1.234,50")]
    [InlineData(" 10")]
    [InlineData("10.")]
    [InlineData("+10")]
    [InlineData("")]
    [InlineData("1234567890123456")]
    public void AC_011_02_Rejects_non_canonical_transport_strings(string input) =>
        Assert.Throws<ValidationException>(() => Money.Parse(input, Currency.BRL));

    [Fact]
    public void JPY_has_no_minor_units() =>
        Assert.Equal(ErrorCodes.InvalidMoneyScale, Assert.Throws<ValidationException>(() => Money.Parse("10.5", Currency.FromCode("JPY"))).Code);

    [Fact]
    public void Operations_between_currencies_are_rejected()
    {
        var ex = Assert.Throws<ValidationException>(() => new Money(1, Currency.BRL) + new Money(1, Currency.FromCode("USD")));
        Assert.Equal(ErrorCodes.CurrencyMismatch, ex.Code);
    }

    [Theory]
    [InlineData("0.00")]
    [InlineData("0.009")]
    [InlineData("1000000000000.00")]
    public void Positive_amount_range_is_enforced(string input)
    {
        Assert.ThrowsAny<DomainException>(() => Money.Parse(input, Currency.BRL).EnsurePositiveInRange());
    }

    [Fact]
    [Trait("AC", "AC-011-03")]
    public void AC_011_03_Splitting_100_in_three_gives_34_33_33()
    {
        var parts = MoneyAllocator.SplitEvenly(T.M(100m), 3).Select(p => p.Amount).ToArray();
        Assert.Equal([33.34m, 33.33m, 33.33m], parts);
    }

    [Fact]
    public void Allocation_of_negative_total_keeps_sign()
    {
        var parts = MoneyAllocator.Allocate(T.M(-0.05m), [1, 1]).Select(p => p.Amount).ToArray();
        Assert.Equal([-0.03m, -0.02m], parts);
    }

    [Fact]
    [Trait("AC", "AC-011-04")]
    public void AC_011_04_Allocation_sums_exactly_and_deviates_less_than_one_minor_unit()
    {
        var gen =
            from cents in Gen.Choose(-10_000_000, 10_000_000)
            from weights in Gen.ArrayOf(Gen.Choose(1, 1000)).Where(w => w.Length is > 0 and <= 12)
            select (cents, weights);

        Props.ForAll(gen, x =>
        {
            var total = T.M(x.cents / 100m);
            var parts = MoneyAllocator.Allocate(total, x.weights);
            Assert.Equal(total.Amount, parts.Sum(p => p.Amount));
            var wsum = x.weights.Sum(w => (decimal)w);
            for (var i = 0; i < parts.Count; i++)
            {
                var exact = total.Amount * x.weights[i] / wsum;
                Assert.True(Math.Abs(parts[i].Amount - exact) < 0.01m);
            }
        });
    }
}
