using Finora.Domain.Common;

namespace Finora.Domain.Ledger;

public enum LedgerAccountKind
{
    Asset,
    Liability,
    Equity,
    Income,
    Expense,
}

public enum JournalEntryType
{
    Opening,
    OpeningAdjustment,
    Settlement,
    Reversal,
    AdjustmentReversal,
    Adjustment,
    Reclassification,
}

/// <summary>Internal ledger account (BR-011-20). One per financial account, per category, plus system accounts.</summary>
public sealed class LedgerAccount
{
    public const string OpeningBalancesCode = "EQUITY:OPENING_BALANCES";

    private LedgerAccount()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public LedgerAccountKind Kind { get; private set; }

    public string? SystemCode { get; private set; }

    public static LedgerAccount Create(Guid workspaceId, LedgerAccountKind kind, string? systemCode = null) => new()
    {
        Id = Ids.New(),
        WorkspaceId = workspaceId,
        Kind = kind,
        SystemCode = systemCode,
    };

    /// <summary>Only allowed while the account has no postings other than opening ones (BR-007-06).</summary>
    public void ChangeKind(LedgerAccountKind kind) => Kind = kind;
}

/// <summary>A posting to be written: positive = debit, negative = credit (BR-011-21).</summary>
public readonly record struct PostingDraft(Guid LedgerAccountId, decimal Amount);

/// <summary>Effect computed by the domain; persisted by the application's LedgerPoster.</summary>
public sealed record JournalEntryDraft(
    JournalEntryType Type,
    DateOnly EffectiveDate,
    DateOnly CompetenceDate,
    IReadOnlyList<PostingDraft> Postings,
    string? Reason = null,
    Guid? TransactionId = null,
    Guid? FinancialAccountId = null,
    Guid? ReversesEntryId = null)
{
    /// <summary>INV-01 / INV-02: ≥ 2 postings, none zero, sum zero.</summary>
    public void EnsureBalanced()
    {
        if (Postings.Count < 2 || Postings.Any(p => p.Amount == 0m) || Postings.Sum(p => p.Amount) != 0m)
        {
            throw new InvalidOperationException($"{ErrorCodes.LedgerInvariantViolation}: unbalanced {Type} entry.");
        }
    }

    public JournalEntryDraft WithTransaction(Guid transactionId) => this with { TransactionId = transactionId };
}

/// <summary>Immutable journal entry (INV-04). Only created from a balanced draft.</summary>
public sealed class JournalEntry
{
    private readonly List<Posting> _postings = [];

    private JournalEntry()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public JournalEntryType Type { get; private set; }

    public Guid? TransactionId { get; private set; }

    public Guid? FinancialAccountId { get; private set; }

    public Guid? ReversesEntryId { get; private set; }

    public DateOnly EffectiveDate { get; private set; }

    public DateOnly CompetenceDate { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid CreatedBy { get; private set; }

    public string? CorrelationId { get; private set; }

    public IReadOnlyList<Posting> Postings => _postings;

    public static JournalEntry FromDraft(Guid workspaceId, string currency, JournalEntryDraft draft, Guid createdBy, DateTimeOffset now, string? correlationId)
    {
        ArgumentNullException.ThrowIfNull(draft);
        draft.EnsureBalanced();
        var entry = new JournalEntry
        {
            Id = Ids.New(),
            WorkspaceId = workspaceId,
            Type = draft.Type,
            TransactionId = draft.TransactionId,
            FinancialAccountId = draft.FinancialAccountId,
            ReversesEntryId = draft.ReversesEntryId,
            EffectiveDate = draft.EffectiveDate,
            CompetenceDate = draft.CompetenceDate,
            Reason = draft.Reason,
            CreatedAt = now,
            CreatedBy = createdBy,
            CorrelationId = correlationId,
        };
        foreach (var p in draft.Postings)
        {
            entry._postings.Add(new Posting(entry, p.LedgerAccountId, p.Amount, currency));
        }

        return entry;
    }
}

public sealed class Posting
{
    private Posting()
    {
        Currency = string.Empty;
    }

    internal Posting(JournalEntry entry, Guid ledgerAccountId, decimal amount, string currency)
    {
        Id = Ids.New();
        WorkspaceId = entry.WorkspaceId;
        JournalEntryId = entry.Id;
        LedgerAccountId = ledgerAccountId;
        Amount = amount;
        Currency = currency;
        EffectiveDate = entry.EffectiveDate;
        CompetenceDate = entry.CompetenceDate;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid JournalEntryId { get; private set; }

    public Guid LedgerAccountId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public DateOnly EffectiveDate { get; private set; }

    public DateOnly CompetenceDate { get; private set; }
}

/// <summary>Balance projection row (BR-011-34). Written only via the LedgerPoster SQL.</summary>
public sealed class AccountBalance
{
    private AccountBalance()
    {
    }

    public Guid LedgerAccountId { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public decimal Balance { get; private set; }

    public int Version { get; private set; }

    public static AccountBalance Create(LedgerAccount account) => new()
    {
        LedgerAccountId = account.Id,
        WorkspaceId = account.WorkspaceId,
        Balance = 0m,
        Version = 1,
    };
}
