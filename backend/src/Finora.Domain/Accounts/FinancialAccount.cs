using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Monetary;

namespace Finora.Domain.Accounts;

public enum AccountType
{
    Checking,
    Savings,
    Cash,
    Investment,
    CreditCard,
    Other,
}

public enum ResourceStatus
{
    Active,
    Archived,
}

/// <summary>Where money is (SPEC-007). Maps 1:1 to an Asset/Liability ledger account.</summary>
public sealed class FinancialAccount
{
    public const int MaxActivePerWorkspace = 200;

    private FinancialAccount()
    {
        Name = string.Empty;
        NameKey = string.Empty;
        Currency = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid LedgerAccountId { get; private set; }

    public string Name { get; private set; }

    public string NameKey { get; private set; }

    public AccountType Type { get; private set; }

    public string Currency { get; private set; }

    public DateOnly OpeningDate { get; private set; }

    public decimal InitialBalance { get; private set; }

    public string? Color { get; private set; }

    public string? Icon { get; private set; }

    public ResourceStatus Status { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsActive => Status == ResourceStatus.Active;

    public static LedgerAccountKind KindFor(AccountType type) =>
        type == AccountType.CreditCard ? LedgerAccountKind.Liability : LedgerAccountKind.Asset;

    /// <summary>BR-007-03: creates the account, its ledger account and, if needed, the OPENING draft.</summary>
    public static (FinancialAccount Account, LedgerAccount Ledger, JournalEntryDraft? Opening) Create(
        Guid workspaceId,
        string name,
        AccountType type,
        Currency currency,
        Money initialBalance,
        DateOnly? openingDate,
        string? color,
        string? icon,
        Guid openingBalancesLedgerId,
        DateOnly today,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (initialBalance.Currency != currency)
        {
            throw new ValidationException(ErrorCodes.CurrencyMismatch, "Moeda do saldo inicial difere da moeda do workspace.", "initialBalance");
        }

        initialBalance.EnsureAbsoluteInRange("initialBalance");
        var opening = BusinessDate.NotFuture(openingDate ?? today, today, "openingDate");
        var ledger = LedgerAccount.Create(workspaceId, KindFor(type));
        var trimmed = Guard.Text(name, "name", 1, 80);
        var account = new FinancialAccount
        {
            Id = Ids.New(),
            WorkspaceId = workspaceId,
            LedgerAccountId = ledger.Id,
            Name = trimmed,
            NameKey = Common.NameKey.From(trimmed),
            Type = type,
            Currency = currency.Code,
            OpeningDate = opening,
            InitialBalance = initialBalance.Amount,
            Color = Guard.Color(color, "color"),
            Icon = Guard.OptionalText(icon, "icon", 40),
            Status = ResourceStatus.Active,
            Version = 1,
            CreatedAt = now,
        };

        var draft = initialBalance.IsZero
            ? null
            : OpeningDraft(JournalEntryType.Opening, account, ledger.Id, openingBalancesLedgerId, initialBalance.Amount, opening);
        return (account, ledger, draft);
    }

    public void UpdateDetails(string? name, string? color, string? icon, bool clearColor = false, bool clearIcon = false)
    {
        EnsureActive();
        if (name is not null)
        {
            Name = Guard.Text(name, "name", 1, 80);
            NameKey = Common.NameKey.From(Name);
        }

        if (color is not null || clearColor)
        {
            Color = Guard.Color(color, "color");
        }

        if (icon is not null || clearIcon)
        {
            Icon = Guard.OptionalText(icon, "icon", 40);
        }
    }

    /// <summary>BR-007-06. Returns true when the ledger nature (asset/liability) changes; the caller updates the ledger account.</summary>
    public bool ChangeType(AccountType newType, bool hasNonOpeningEntries)
    {
        EnsureActive();
        if (newType == Type)
        {
            return false;
        }

        var natureChanges = KindFor(newType) != KindFor(Type);
        if (natureChanges && hasNonOpeningEntries)
        {
            throw new BusinessRuleException(ErrorCodes.AccountTypeChangeNotAllowed, "Não é possível mudar a natureza (ativo/passivo) de uma conta com movimentações.", "type");
        }

        Type = newType;
        return natureChanges;
    }

    /// <summary>BR-007-05: initial balance / opening date changes produce OPENING_ADJUSTMENT drafts, never updates.</summary>
    public IReadOnlyList<JournalEntryDraft> ChangeOpening(Money? newInitialBalance, DateOnly? newOpeningDate, DateOnly? firstSettlementDate, Guid openingBalancesLedgerId, DateOnly today)
    {
        EnsureActive();
        var drafts = new List<JournalEntryDraft>();
        var targetDate = newOpeningDate is null ? OpeningDate : BusinessDate.NotFuture(newOpeningDate.Value, today, "openingDate");
        if (firstSettlementDate is not null && targetDate > firstSettlementDate.Value)
        {
            throw new BusinessRuleException(ErrorCodes.OpeningDateAfterTransactions, "A data de abertura não pode ser posterior à primeira movimentação da conta.", "openingDate");
        }

        var target = newInitialBalance?.EnsureAbsoluteInRange("initialBalance").Amount ?? InitialBalance;
        if (newInitialBalance is { } nb && nb.Currency.Code != Currency)
        {
            throw new ValidationException(ErrorCodes.CurrencyMismatch, "Moeda do saldo inicial difere da moeda da conta.", "initialBalance");
        }

        if (targetDate != OpeningDate)
        {
            if (InitialBalance != 0m)
            {
                drafts.Add(OpeningDraft(JournalEntryType.OpeningAdjustment, this, LedgerAccountId, openingBalancesLedgerId, -InitialBalance, OpeningDate));
            }

            if (target != 0m)
            {
                drafts.Add(OpeningDraft(JournalEntryType.OpeningAdjustment, this, LedgerAccountId, openingBalancesLedgerId, target, targetDate));
            }
        }
        else if (target != InitialBalance)
        {
            drafts.Add(OpeningDraft(JournalEntryType.OpeningAdjustment, this, LedgerAccountId, openingBalancesLedgerId, target - InitialBalance, targetDate));
        }

        OpeningDate = targetDate;
        InitialBalance = target;
        return drafts;
    }

    /// <summary>BR-007-08. Preconditions are evaluated by the use case under a row lock.</summary>
    public void Archive(decimal currentBalance, int plannedTransactions, int activeSeries, DateTimeOffset now)
    {
        if (!IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.AlreadyArchived, "A conta já está arquivada.");
        }

        if (currentBalance != 0m)
        {
            throw new BusinessRuleException(ErrorCodes.AccountBalanceNotZero, $"A conta só pode ser arquivada com saldo zero (saldo atual: {currentBalance:0.00}).");
        }

        if (plannedTransactions > 0)
        {
            throw new BusinessRuleException(ErrorCodes.AccountHasPlannedTransactions, $"A conta possui {plannedTransactions} movimentação(ões) prevista(s) em aberto.");
        }

        if (activeSeries > 0)
        {
            throw new BusinessRuleException(ErrorCodes.AccountHasActiveSeries, $"A conta é usada por {activeSeries} recorrência(s) ativa(s).");
        }

        Status = ResourceStatus.Archived;
        ArchivedAt = now;
    }

    public void Unarchive()
    {
        if (IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.NotArchived, "A conta não está arquivada.");
        }

        Status = ResourceStatus.Active;
        ArchivedAt = null;
    }

    public void EnsureActive()
    {
        if (!IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.AccountArchived, "A conta está arquivada.", "accountId");
        }
    }

    public void BumpVersion() => Version++;

    private static JournalEntryDraft OpeningDraft(JournalEntryType type, FinancialAccount account, Guid ledgerId, Guid equityId, decimal amount, DateOnly date) =>
        new(type, date, date, [new PostingDraft(ledgerId, amount), new PostingDraft(equityId, -amount)], FinancialAccountId: account.Id);
}
