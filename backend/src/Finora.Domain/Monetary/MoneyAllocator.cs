namespace Finora.Domain.Monetary;

/// <summary>
/// Largest-remainder allocation (BR-011-11): parts are floored to the minor unit, then the remaining
/// minor units go one by one to the parts with the largest remainders, ties broken by lowest index.
/// Guarantees Σ parts == total exactly.
/// </summary>
public static class MoneyAllocator
{
    public static IReadOnlyList<Money> Allocate(Money total, IReadOnlyList<int> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (weights.Count == 0 || weights.Any(w => w <= 0))
        {
            throw new ArgumentException("Weights must be positive and non-empty.", nameof(weights));
        }

        var unit = total.Currency.MinorUnit;
        var totalUnits = total.Amount / unit; // integral by construction of Money
        var sign = Math.Sign(totalUnits);
        var absUnits = Math.Abs(totalUnits);
        decimal weightSum = weights.Sum(w => (decimal)w);

        var floors = new decimal[weights.Count];
        var remainders = new decimal[weights.Count];
        decimal allocated = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            var exact = absUnits * weights[i] / weightSum;
            floors[i] = decimal.Floor(exact);
            remainders[i] = exact - floors[i];
            allocated += floors[i];
        }

        var leftover = (int)(absUnits - allocated);
        var order = Enumerable.Range(0, weights.Count)
            .OrderByDescending(i => remainders[i])
            .ThenBy(i => i)
            .Take(leftover);
        foreach (var i in order)
        {
            floors[i] += 1;
        }

        return floors.Select(f => new Money(sign * f * unit, total.Currency)).ToArray();
    }

    public static IReadOnlyList<Money> SplitEvenly(Money total, int parts) =>
        Allocate(total, Enumerable.Repeat(1, parts).ToArray());
}
