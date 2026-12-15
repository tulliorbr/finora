using Finora.Domain.Common;
using Finora.Domain.Recurrence;
using FsCheck.Fluent;

namespace Finora.Domain.Tests;

public class RecurrenceTests
{
    [Fact]
    [Trait("AC", "AC-009-10")]
    public void AC_009_10_Monthly_anchor_31_clamps_to_month_end()
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Monthly, 1, new DateOnly(2027, 1, 31), RecurrenceEndType.Never, null, null);
        var dates = Enumerable.Range(0, 5).Select(rule.OccurrenceDate).ToArray();
        Assert.Equal([new(2027, 1, 31), new(2027, 2, 28), new(2027, 3, 31), new(2027, 4, 30), new DateOnly(2027, 5, 31)], dates);
        var leap = new RecurrenceRule(RecurrenceFrequency.Monthly, 1, new DateOnly(2028, 1, 31), RecurrenceEndType.Never, null, null);
        Assert.Equal(new DateOnly(2028, 2, 29), leap.OccurrenceDate(1));
    }

    [Fact]
    public void Yearly_feb_29_falls_back_to_feb_28()
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Yearly, 1, new DateOnly(2028, 2, 29), RecurrenceEndType.Never, null, null);
        Assert.Equal(new DateOnly(2029, 2, 28), rule.OccurrenceDate(1));
        Assert.Equal(new DateOnly(2032, 2, 29), rule.OccurrenceDate(4));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    public void Invalid_interval_is_rejected(int interval) =>
        Assert.Equal(ErrorCodes.InvalidRecurrenceRule, Assert.Throws<ValidationException>(() => new RecurrenceRule(RecurrenceFrequency.Weekly, interval, new DateOnly(2027, 1, 1), RecurrenceEndType.Never, null, null)).Code);

    [Fact]
    [Trait("AC", "AC-009-11")]
    public void AC_009_11_Generated_dates_are_increasing_bounded_and_counted()
    {
        var gen =
            from freq in Gen.Elements(RecurrenceFrequency.Weekly, RecurrenceFrequency.Monthly, RecurrenceFrequency.Yearly)
            from interval in Gen.Choose(1, 12)
            from dayOffset in Gen.Choose(0, 3650)
            from endKind in Gen.Choose(0, 2)
            from count in Gen.Choose(1, 360)
            from untilOffset in Gen.Choose(0, 2000)
            select (freq, interval, start: new DateOnly(2020, 1, 1).AddDays(dayOffset), endKind, count, untilOffset);

        Props.ForAll(gen, g =>
        {
            var end = (RecurrenceEndType)g.endKind;
            var rule = new RecurrenceRule(g.freq, g.interval, g.start, end, g.start.AddDays(g.untilOffset), g.count);
            var horizon = BusinessDate.Max;
            var occ = rule.Occurrences(0, horizon).Take(400).ToList();
            Assert.NotEmpty(occ);
            Assert.Equal(g.start, occ[0].Date);
            for (var i = 1; i < occ.Count; i++)
            {
                Assert.True(occ[i].Date > occ[i - 1].Date);
                Assert.Equal(occ[i - 1].Index + 1, occ[i].Index);
            }

            if (end == RecurrenceEndType.Count)
            {
                Assert.Equal(Math.Min(g.count, occ.Count), occ.Count);
                Assert.True(occ.Count <= g.count);
            }

            if (end == RecurrenceEndType.UntilDate)
            {
                Assert.All(occ, o => Assert.True(o.Date <= g.start.AddDays(g.untilOffset)));
            }
        }, 200);
    }

    [Fact]
    public void Count_end_produces_exactly_n_within_horizon()
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Weekly, 1, new DateOnly(2027, 1, 4), RecurrenceEndType.Count, null, 10);
        Assert.Equal(10, rule.Occurrences(0, new DateOnly(2030, 1, 1)).Count());
        Assert.Equal(5, rule.Occurrences(5, new DateOnly(2030, 1, 1)).Count());
    }
}
