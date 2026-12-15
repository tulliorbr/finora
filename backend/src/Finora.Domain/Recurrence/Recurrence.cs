using Finora.Domain.Common;
using Finora.Domain.Monetary;
using Finora.Domain.Transactions;

namespace Finora.Domain.Recurrence;

public enum RecurrenceFrequency
{
    Weekly,
    Monthly,
    Yearly,
}

public enum RecurrenceEndType
{
    Never,
    UntilDate,
    Count,
}

public enum SeriesStatus
{
    Active,
    Ended,
}

public enum SeriesEditScope
{
    This,
    ThisAndFuture,
    All,
}

/// <summary>Recurrence rule (SPEC-009 §6.1). Dates are always computed from the anchor (BR-009-20).</summary>
public sealed record RecurrenceRule
{
    public const int MaxCount = 360;

    public RecurrenceRule(RecurrenceFrequency frequency, int interval, DateOnly startDate, RecurrenceEndType endType, DateOnly? untilDate, int? occurrenceCount)
    {
        if (interval is < 1 or > 12)
        {
            throw new ValidationException(ErrorCodes.InvalidRecurrenceRule, "O intervalo deve estar entre 1 e 12.", "interval");
        }

        BusinessDate.InRange(startDate, "startDate");
        switch (endType)
        {
            case RecurrenceEndType.UntilDate when untilDate is null || untilDate < startDate:
                throw new ValidationException(ErrorCodes.InvalidRecurrenceRule, "A data final deve ser igual ou posterior ao início.", "untilDate");
            case RecurrenceEndType.Count when occurrenceCount is null or < 1 or > MaxCount:
                throw new ValidationException(ErrorCodes.InvalidRecurrenceRule, $"A quantidade de ocorrências deve estar entre 1 e {MaxCount}.", "occurrenceCount");
            case RecurrenceEndType.UntilDate:
                BusinessDate.InRange(untilDate!.Value, "untilDate");
                break;
        }

        Frequency = frequency;
        Interval = interval;
        StartDate = startDate;
        EndType = endType;
        UntilDate = endType == RecurrenceEndType.UntilDate ? untilDate : null;
        OccurrenceCount = endType == RecurrenceEndType.Count ? occurrenceCount : null;
    }

    public RecurrenceFrequency Frequency { get; }

    public int Interval { get; }

    public DateOnly StartDate { get; }

    public RecurrenceEndType EndType { get; }

    public DateOnly? UntilDate { get; }

    public int? OccurrenceCount { get; }

    /// <summary>Date of occurrence n (n ≥ 0). Month/year arithmetic clamps to the last day of the month from the anchor.</summary>
    public DateOnly OccurrenceDate(int n)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(n);
        return Frequency switch
        {
            RecurrenceFrequency.Weekly => StartDate.AddDays(7 * Interval * n),
            RecurrenceFrequency.Monthly => StartDate.AddMonths(Interval * n),
            RecurrenceFrequency.Yearly => StartDate.AddYears(Interval * n),
            _ => throw new InvalidOperationException(),
        };
    }

    public bool Includes(int n, DateOnly date) => EndType switch
    {
        RecurrenceEndType.Count => n < OccurrenceCount,
        RecurrenceEndType.UntilDate => date <= UntilDate,
        _ => date <= BusinessDate.Max,
    };

    /// <summary>Occurrences with index ≥ fromIndex and date ≤ horizon, respecting the end.</summary>
    public IEnumerable<(int Index, DateOnly Date)> Occurrences(int fromIndex, DateOnly horizon)
    {
        for (var n = Math.Max(0, fromIndex); ; n++)
        {
            var d = OccurrenceDate(n);
            if (d > horizon || !Includes(n, d))
            {
                yield break;
            }

            yield return (n, d);
        }
    }
}

/// <summary>Series of planned occurrences (BR-009-20..27).</summary>
public sealed class RecurringSeries
{
    /// <summary>Materialization horizon (BR-009-21).</summary>
    public const int HorizonMonths = 12;

    private RecurringSeries()
    {
        Description = string.Empty;
        Currency = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public TransactionType Type { get; private set; }

    public string Description { get; private set; }

    public string? Notes { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid CategoryId { get; private set; }

    public RecurrenceFrequency Frequency { get; private set; }

    public int Interval { get; private set; }

    public DateOnly StartDate { get; private set; }

    public RecurrenceEndType EndType { get; private set; }

    public DateOnly? UntilDate { get; private set; }

    public int? OccurrenceCount { get; private set; }

    public SeriesStatus Status { get; private set; }

    /// <summary>Highest occurrence index already materialized (−1 = none).</summary>
    public int MaterializedUntilIndex { get; private set; }

    public Guid? SplitFromSeriesId { get; private set; }

    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid CreatedBy { get; private set; }

    public RecurrenceRule Rule => new(Frequency, Interval, StartDate, EndType, UntilDate, OccurrenceCount);

    public static DateOnly Horizon(DateOnly today) => today.AddMonths(HorizonMonths);

    public static RecurringSeries Create(
        Guid workspaceId,
        Currency currency,
        TransactionType type,
        string description,
        string? notes,
        Money amount,
        AccountRef account,
        CategoryRef category,
        RecurrenceRule rule,
        OperationContext ctx,
        Guid? splitFrom = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(category);

        // Reuse transaction validation for template coherence (type, account, category, amount).
        _ = Transaction.CreateIncomeOrExpense(workspaceId, currency, type, false, description, notes, amount, account, category, null, rule.StartDate, null, ctx);
        var s = new RecurringSeries
        {
            Id = Ids.New(),
            WorkspaceId = workspaceId,
            Type = type,
            Description = Guard.Text(description, "description", 1, 200),
            Notes = Guard.OptionalText(notes, "notes", 2000),
            Amount = amount.Amount,
            Currency = currency.Code,
            AccountId = account.Id,
            CategoryId = category.Id,
            Status = SeriesStatus.Active,
            MaterializedUntilIndex = -1,
            SplitFromSeriesId = splitFrom,
            Version = 1,
            CreatedAt = ctx.Now,
            CreatedBy = ctx.UserId,
        };
        s.ApplyRule(rule);
        return s;
    }

    public IEnumerable<(int Index, DateOnly Date)> PendingOccurrences(DateOnly today) =>
        Status == SeriesStatus.Active ? Rule.Occurrences(MaterializedUntilIndex + 1, Horizon(today)) : [];

    public void MarkMaterialized(int index)
    {
        if (index > MaterializedUntilIndex)
        {
            MaterializedUntilIndex = index;
        }
    }

    public void EnsureVersion(int expectedVersion)
    {
        if (expectedVersion != Version)
        {
            throw new ConcurrencyConflictException(Version);
        }
    }

    /// <summary>ALL scope: template changes (rule unchanged).</summary>
    public void UpdateTemplate(string? description, string? notes, Money? amount, Guid? accountId, Guid? categoryId)
    {
        EnsureActive();
        if (description is not null)
        {
            Description = Guard.Text(description, "description", 1, 200);
        }

        if (notes is not null)
        {
            Notes = Guard.OptionalText(notes, "notes", 2000);
        }

        if (amount is { } a)
        {
            Amount = a.EnsurePositiveInRange().Amount;
        }

        if (accountId is { } acc)
        {
            AccountId = acc;
        }

        if (categoryId is { } cat)
        {
            CategoryId = cat;
        }

        Version++;
    }

    /// <summary>THIS_AND_FUTURE split: the original ends the day before the split occurrence (BR-009-24).</summary>
    public void EndBefore(DateOnly splitDate)
    {
        EnsureActive();
        var until = splitDate.AddDays(-1);
        if (until < StartDate)
        {
            // Split at the first occurrence: the original series produces nothing more.
            EndType = RecurrenceEndType.UntilDate;
            UntilDate = StartDate;
        }
        else
        {
            EndType = RecurrenceEndType.UntilDate;
            UntilDate = until;
        }

        Status = SeriesStatus.Ended;
        Version++;
    }

    /// <summary>BR-009-25.</summary>
    public void End(DateOnly lastDate)
    {
        EnsureActive();
        BusinessDate.InRange(lastDate, "lastDate");
        EndType = RecurrenceEndType.UntilDate;
        UntilDate = lastDate < StartDate ? StartDate : lastDate;
        Status = SeriesStatus.Ended;
        Version++;
    }

    private void ApplyRule(RecurrenceRule rule)
    {
        Frequency = rule.Frequency;
        Interval = rule.Interval;
        StartDate = rule.StartDate;
        EndType = rule.EndType;
        UntilDate = rule.UntilDate;
        OccurrenceCount = rule.OccurrenceCount;
    }

    private void EnsureActive()
    {
        if (Status != SeriesStatus.Active)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidStateTransition, "A recorrência já foi encerrada.");
        }
    }
}
