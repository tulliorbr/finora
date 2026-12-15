using Finora.Domain.Categories;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Monetary;

namespace Finora.Domain.Transactions;

public enum TransactionType
{
    Income,
    Expense,
    Transfer,
}

public enum TransactionStatus
{
    Planned,
    Settled,
    PartiallyReversed,
    Reversed,
    Cancelled,
}

public enum TransactionOrigin
{
    Manual,
    Recurrence,
    Import,
    Integration,
}

/// <summary>Snapshot of a financial account used for validation by the aggregate.</summary>
public sealed record AccountRef(Guid Id, Guid LedgerAccountId, bool IsActive, string Currency);

/// <summary>Snapshot of a category used for validation by the aggregate.</summary>
public sealed record CategoryRef(Guid Id, Guid LedgerAccountId, CategoryKind Kind, bool IsActive);

/// <summary>Who/when of an operation. <see cref="Today"/> is today in the workspace time zone (BR-011-42).</summary>
public sealed record OperationContext(Guid UserId, DateOnly Today, DateTimeOffset Now);

/// <summary>
/// Business intent (SPEC-009/010). Effects are returned as <see cref="JournalEntryDraft"/>s and never applied by update.
/// Net effect invariant (INV-010-A): while not fully reversed, exactly two ledger accounts carry +R and −R, R = Amount − ReversedAmount.
/// </summary>
public sealed class Transaction
{
    public const string DefaultTransferDescription = "Transferência";

    private Transaction()
    {
        Description = string.Empty;
        Currency = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public TransactionType Type { get; private set; }

    public TransactionStatus Status { get; private set; }

    public string Description { get; private set; }

    public string? Notes { get; private set; }

    public string Currency { get; private set; }

    public decimal Amount { get; private set; }

    public decimal? PlannedAmount { get; private set; }

    public decimal ReversedAmount { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid AccountLedgerId { get; private set; }

    public Guid? DestinationAccountId { get; private set; }

    public Guid? CategoryId { get; private set; }

    /// <summary>Ledger account of the category (income/expense) or of the destination account (transfer).</summary>
    public Guid CounterLedgerId { get; private set; }

    public DateOnly CompetenceDate { get; private set; }

    public DateOnly? DueDate { get; private set; }

    public DateOnly? SettlementDate { get; private set; }

    public Guid? SettlementEntryId { get; private set; }

    public string? CancelReason { get; private set; }

    public Guid? SeriesId { get; private set; }

    public int? OccurrenceIndex { get; private set; }

    public bool IsSeriesException { get; private set; }

    public TransactionOrigin Origin { get; private set; }

    public Guid? ImportRowId { get; private set; }

    public string? ExternalId { get; private set; }

    public string? Fingerprint { get; private set; }

    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid UpdatedBy { get; private set; }

    public decimal RemainingAmount => Amount - ReversedAmount;

    public bool HasLedgerEffect => Status is TransactionStatus.Settled or TransactionStatus.PartiallyReversed or TransactionStatus.Reversed;

    public bool IsOverdue(DateOnly today) => Status == TransactionStatus.Planned && DueDate < today;

    /// <summary>Ledger account debited by the effect (+R).</summary>
    public Guid DebitLedgerId => Type switch
    {
        TransactionType.Expense => CounterLedgerId,
        TransactionType.Income => AccountLedgerId,
        _ => CounterLedgerId,
    };

    /// <summary>Ledger account credited by the effect (−R).</summary>
    public Guid CreditLedgerId => Type switch
    {
        TransactionType.Expense => AccountLedgerId,
        TransactionType.Income => CounterLedgerId,
        _ => AccountLedgerId,
    };

    /// <summary>Signed effect of a planned/remaining amount on a given financial account (for projections).</summary>
    public decimal SignedEffectOn(Guid accountId)
    {
        var r = Status == TransactionStatus.Planned ? Amount : RemainingAmount;
        return Type switch
        {
            TransactionType.Income when accountId == AccountId => r,
            TransactionType.Expense when accountId == AccountId => -r,
            TransactionType.Transfer when accountId == AccountId => -r,
            TransactionType.Transfer when accountId == DestinationAccountId => r,
            _ => 0m,
        };
    }

    /// <summary>INV-010-A: the current net effect computed from state.</summary>
    public IReadOnlyList<PostingDraft> NetEffect()
    {
        if (!HasLedgerEffect || RemainingAmount == 0m)
        {
            return [];
        }

        return [new PostingDraft(DebitLedgerId, RemainingAmount), new PostingDraft(CreditLedgerId, -RemainingAmount)];
    }

    // ------------------------------------------------------------------ creation

    public static (Transaction Transaction, JournalEntryDraft? Settlement) CreateIncomeOrExpense(
        Guid workspaceId,
        Currency currency,
        TransactionType type,
        bool settled,
        string description,
        string? notes,
        Money amount,
        AccountRef account,
        CategoryRef category,
        DateOnly? competenceDate,
        DateOnly? dueDate,
        DateOnly? settlementDate,
        OperationContext ctx,
        TransactionOrigin origin = TransactionOrigin.Manual)
    {
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(ctx);
        if (type == TransactionType.Transfer)
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Use createTransfer para transferências.", "type");
        }

        if (category is null)
        {
            throw new ValidationException(ErrorCodes.CategoryRequired, "Categoria é obrigatória para receitas e despesas.", "categoryId");
        }

        EnsureAccountUsable(account, currency, "accountId");
        EnsureCategoryUsable(category, type);
        var tx = NewTransaction(workspaceId, currency, type, description, notes, amount, ctx, origin);
        tx.AccountId = account.Id;
        tx.AccountLedgerId = account.LedgerAccountId;
        tx.CategoryId = category.Id;
        tx.CounterLedgerId = category.LedgerAccountId;
        return (tx, tx.InitializeDates(settled, competenceDate, dueDate, settlementDate, ctx));
    }

    public static (Transaction Transaction, JournalEntryDraft? Settlement) CreateTransfer(
        Guid workspaceId,
        Currency currency,
        bool settled,
        string? description,
        string? notes,
        Money amount,
        AccountRef from,
        AccountRef to,
        DateOnly? competenceDate,
        DateOnly? dueDate,
        DateOnly? settlementDate,
        OperationContext ctx)
    {
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(ctx);
        if (from.Id == to.Id)
        {
            throw new BusinessRuleException(ErrorCodes.SameAccountTransfer, "Origem e destino devem ser contas diferentes.", "toAccountId");
        }

        EnsureAccountUsable(from, currency, "fromAccountId");
        EnsureAccountUsable(to, currency, "toAccountId");
        var tx = NewTransaction(workspaceId, currency, TransactionType.Transfer, string.IsNullOrWhiteSpace(description) ? DefaultTransferDescription : description, notes, amount, ctx, TransactionOrigin.Manual);
        tx.AccountId = from.Id;
        tx.AccountLedgerId = from.LedgerAccountId;
        tx.DestinationAccountId = to.Id;
        tx.CounterLedgerId = to.LedgerAccountId;
        return (tx, tx.InitializeDates(settled, competenceDate, dueDate, settlementDate, ctx));
    }

    /// <summary>Planned occurrence generated from a recurring series (BR-009-21).</summary>
    public static Transaction CreateOccurrence(
        Guid workspaceId,
        Currency currency,
        TransactionType type,
        string description,
        string? notes,
        Money amount,
        AccountRef account,
        CategoryRef category,
        Guid seriesId,
        int occurrenceIndex,
        DateOnly date,
        OperationContext ctx)
    {
        var (tx, _) = CreateIncomeOrExpense(workspaceId, currency, type, settled: false, description, notes, amount, account, category, date, date, null, ctx, TransactionOrigin.Recurrence);
        tx.SeriesId = seriesId;
        tx.OccurrenceIndex = occurrenceIndex;
        return tx;
    }

    public void SetImportOrigin(TransactionOrigin origin, Guid? importRowId, string? externalId, string? fingerprint)
    {
        Origin = origin;
        ImportRowId = importRowId;
        ExternalId = externalId;
        Fingerprint = fingerprint;
    }

    // ------------------------------------------------------------------ lifecycle

    public void EnsureVersion(int expectedVersion)
    {
        if (expectedVersion != Version)
        {
            throw new ConcurrencyConflictException(Version);
        }
    }

    /// <summary>Called by the application after the settlement entry is persisted.</summary>
    public void MarkSettlementEntry(Guid entryId) => SettlementEntryId = entryId;

    /// <summary>BR-009-05/06, BR-010-04.</summary>
    public JournalEntryDraft Settle(DateOnly? settlementDate, Money? amount, AccountRef account, CategoryRef? category, AccountRef? destination, OperationContext ctx)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(ctx);
        EnsureStatus(TransactionStatus.Planned);
        var currency = Monetary.Currency.FromCode(Currency);
        var date = BusinessDate.NotFuture(settlementDate ?? ctx.Today, ctx.Today, "settlementDate");

        if (Type == TransactionType.Transfer)
        {
            if (account.Id != AccountId)
            {
                throw new BusinessRuleException(ErrorCodes.InvalidValue, "As contas de uma transferência prevista não podem ser alteradas na liquidação.", "accountId");
            }

            EnsureAccountUsable(account, currency, "accountId");
            EnsureAccountUsable(destination ?? throw new ArgumentNullException(nameof(destination)), currency, "destinationAccountId");
        }
        else
        {
            EnsureAccountUsable(account, currency, "accountId");
            EnsureCategoryUsable(category ?? throw new ArgumentNullException(nameof(category)), Type);
            AccountId = account.Id;
            AccountLedgerId = account.LedgerAccountId;
        }

        if (amount is { } a)
        {
            var settledAmount = EnsureCurrency(a, currency).EnsurePositiveInRange().Amount;
            if (settledAmount != Amount)
            {
                PlannedAmount = Amount;
                Amount = settledAmount;
            }
        }

        SettlementDate = date;
        Status = TransactionStatus.Settled;
        Touch(ctx);
        return SettlementDraft();
    }

    /// <summary>BR-009-08.</summary>
    public void Cancel(string? reason, OperationContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        EnsureStatus(TransactionStatus.Planned);
        CancelReason = Guard.OptionalText(reason, "reason", 500);
        Status = TransactionStatus.Cancelled;
        Touch(ctx);
    }

    /// <summary>BR-009-07: planned → any field; settled → descriptive only.</summary>
    public void Update(
        string? description,
        string? notes,
        Money? amount,
        AccountRef? account,
        CategoryRef? category,
        DateOnly? competenceDate,
        DateOnly? dueDate,
        OperationContext ctx,
        bool markAsSeriesException = false)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        var financialChange = amount is not null || account is not null || category is not null || competenceDate is not null || dueDate is not null;
        switch (Status)
        {
            case TransactionStatus.Planned:
                break;
            case TransactionStatus.Settled or TransactionStatus.PartiallyReversed when financialChange:
                throw new BusinessRuleException(ErrorCodes.FieldRequiresAdjustment, "Movimentações efetivadas só podem ter valor, conta, datas ou categoria alterados por ajuste ou reclassificação.");
            case TransactionStatus.Settled or TransactionStatus.PartiallyReversed:
                break;
            default:
                throw new BusinessRuleException(ErrorCodes.InvalidStateTransition, "Esta movimentação não pode ser editada no estado atual.");
        }

        var currency = Monetary.Currency.FromCode(Currency);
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
            Amount = EnsureCurrency(a, currency).EnsurePositiveInRange().Amount;
        }

        if (account is not null)
        {
            if (Type == TransactionType.Transfer)
            {
                throw new BusinessRuleException(ErrorCodes.InvalidValue, "Contas de transferência prevista não podem ser alteradas; cancele e crie outra.", "accountId");
            }

            EnsureAccountUsable(account, currency, "accountId");
            AccountId = account.Id;
            AccountLedgerId = account.LedgerAccountId;
        }

        if (category is not null)
        {
            if (Type == TransactionType.Transfer)
            {
                throw new ValidationException(ErrorCodes.InvalidValue, "Transferências não têm categoria.", "categoryId");
            }

            EnsureCategoryUsable(category, Type);
            CategoryId = category.Id;
            CounterLedgerId = category.LedgerAccountId;
        }

        if (competenceDate is { } c)
        {
            CompetenceDate = BusinessDate.InRange(c, "competenceDate");
        }

        if (dueDate is { } d)
        {
            DueDate = BusinessDate.InRange(d, "dueDate");
        }

        if (markAsSeriesException && SeriesId is not null)
        {
            IsSeriesException = true;
        }

        Touch(ctx);
    }

    /// <summary>Used by series edits (ALL / THIS_AND_FUTURE): series-driven cancellation of non-exception planned occurrences.</summary>
    public void CancelBySeries(string reason, OperationContext ctx)
    {
        if (Status == TransactionStatus.Planned)
        {
            Cancel(reason, ctx);
        }
    }

    // ------------------------------------------------------------------ corrections (SPEC-010)

    /// <summary>BR-010-10..17: compensating entry dated at the reversal date.</summary>
    public JournalEntryDraft Reverse(Money? amount, DateOnly? reversalDate, string? reason, OperationContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if (Status is not (TransactionStatus.Settled or TransactionStatus.PartiallyReversed))
        {
            throw new BusinessRuleException(ErrorCodes.InvalidStateTransition, "Somente movimentações efetivadas podem ser estornadas.");
        }

        var why = RequireReason(reason);
        var currency = Monetary.Currency.FromCode(Currency);
        var remaining = RemainingAmount;
        var value = amount is { } a ? EnsureCurrency(a, currency).EnsurePositiveInRange().Amount : remaining;
        if (value > remaining)
        {
            throw new BusinessRuleException(ErrorCodes.ReversalExceedsRemaining, $"O estorno não pode exceder o valor restante ({remaining:0.00}).", "amount");
        }

        if (Type == TransactionType.Transfer && value != remaining)
        {
            throw new BusinessRuleException(ErrorCodes.PartialReversalNotAllowed, "Transferências só podem ser estornadas integralmente.", "amount");
        }

        var date = BusinessDate.NotFuture(reversalDate ?? ctx.Today, ctx.Today, "reversalDate");
        if (date < SettlementDate)
        {
            throw new ValidationException(ErrorCodes.InvalidReversalDate, "A data do estorno não pode ser anterior à liquidação.", "reversalDate");
        }

        var draft = new JournalEntryDraft(
            JournalEntryType.Reversal,
            date,
            date,
            [new PostingDraft(DebitLedgerId, -value), new PostingDraft(CreditLedgerId, value)],
            why,
            Id,
            ReversesEntryId: SettlementEntryId);

        ReversedAmount += value;
        Status = ReversedAmount == Amount ? TransactionStatus.Reversed : TransactionStatus.PartiallyReversed;
        Touch(ctx);
        return draft;
    }

    /// <summary>BR-010-20..24: reverse the current effect at the original dates and re-post at the corrected ones.</summary>
    public IReadOnlyList<JournalEntryDraft> Adjust(
        Money? amount,
        AccountRef? account,
        AccountRef? destination,
        DateOnly? settlementDate,
        DateOnly? competenceDate,
        string? reason,
        OperationContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if (Status != TransactionStatus.Settled)
        {
            throw new BusinessRuleException(ErrorCodes.AdjustmentNotAllowed, "Ajuste só é permitido em movimentações efetivadas sem estornos.");
        }

        var why = RequireReason(reason);
        var currency = Monetary.Currency.FromCode(Currency);
        var newAmount = amount is { } a ? EnsureCurrency(a, currency).EnsurePositiveInRange().Amount : Amount;
        var newSettlement = settlementDate is { } s ? BusinessDate.NotFuture(s, ctx.Today, "settlementDate") : SettlementDate!.Value;
        var newCompetence = competenceDate is { } c ? BusinessDate.InRange(c, "competenceDate") : CompetenceDate;
        var newAccount = account ?? new AccountRef(AccountId, AccountLedgerId, true, Currency);
        if (account is not null)
        {
            EnsureAccountUsable(account, currency, "accountId");
        }

        if (destination is not null && Type != TransactionType.Transfer)
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Somente transferências possuem conta de destino.", "destinationAccountId");
        }

        var newCounter = CounterLedgerId;
        Guid? newDestinationId = DestinationAccountId;
        if (destination is not null)
        {
            EnsureAccountUsable(destination, currency, "destinationAccountId");
            newCounter = destination.LedgerAccountId;
            newDestinationId = destination.Id;
        }

        if (Type == TransactionType.Transfer && newAccount.Id == newDestinationId)
        {
            throw new BusinessRuleException(ErrorCodes.SameAccountTransfer, "Origem e destino devem ser contas diferentes.", "destinationAccountId");
        }

        if (newAmount == Amount && newAccount.Id == AccountId && newDestinationId == DestinationAccountId && newSettlement == SettlementDate && newCompetence == CompetenceDate)
        {
            throw new BusinessRuleException(ErrorCodes.NoChanges, "Nenhuma alteração informada.");
        }

        var reversal = new JournalEntryDraft(
            JournalEntryType.AdjustmentReversal,
            SettlementDate!.Value,
            CompetenceDate,
            NetEffect().Select(p => p with { Amount = -p.Amount }).ToArray(),
            why,
            Id,
            ReversesEntryId: SettlementEntryId);

        Amount = newAmount;
        AccountId = newAccount.Id;
        AccountLedgerId = newAccount.LedgerAccountId;
        DestinationAccountId = newDestinationId;
        CounterLedgerId = newCounter;
        SettlementDate = newSettlement;
        CompetenceDate = newCompetence;

        var adjustment = new JournalEntryDraft(JournalEntryType.Adjustment, newSettlement, newCompetence, NetEffect(), why, Id);
        Touch(ctx);
        return [reversal, adjustment];
    }

    /// <summary>BR-010-30..32: move the net effect from the current category to a new one.</summary>
    public JournalEntryDraft Reclassify(CategoryRef newCategory, string? reason, OperationContext ctx)
    {
        ArgumentNullException.ThrowIfNull(newCategory);
        ArgumentNullException.ThrowIfNull(ctx);
        if (Type == TransactionType.Transfer)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidStateTransition, "Transferências não têm categoria.");
        }

        if (Status is not (TransactionStatus.Settled or TransactionStatus.PartiallyReversed))
        {
            throw new BusinessRuleException(ErrorCodes.InvalidStateTransition, "Somente movimentações efetivadas com saldo podem ser reclassificadas.");
        }

        EnsureCategoryUsable(newCategory, Type);
        if (newCategory.Id == CategoryId)
        {
            throw new BusinessRuleException(ErrorCodes.NoChanges, "A movimentação já está nesta categoria.", "categoryId");
        }

        var r = RemainingAmount;
        var sign = Type == TransactionType.Expense ? 1m : -1m; // category side of the effect
        var draft = new JournalEntryDraft(
            JournalEntryType.Reclassification,
            SettlementDate!.Value,
            CompetenceDate,
            [new PostingDraft(newCategory.LedgerAccountId, sign * r), new PostingDraft(CounterLedgerId, -sign * r)],
            Guard.OptionalText(reason, "reason", 500),
            Id);
        CategoryId = newCategory.Id;
        CounterLedgerId = newCategory.LedgerAccountId;
        Touch(ctx);
        return draft;
    }

    // ------------------------------------------------------------------ helpers

    private static Transaction NewTransaction(Guid workspaceId, Currency currency, TransactionType type, string description, string? notes, Money amount, OperationContext ctx, TransactionOrigin origin) => new()
    {
        Id = Ids.New(),
        WorkspaceId = workspaceId,
        Type = type,
        Description = Guard.Text(description, "description", 1, 200),
        Notes = Guard.OptionalText(notes, "notes", 2000),
        Currency = currency.Code,
        Amount = EnsureCurrency(amount, currency).EnsurePositiveInRange().Amount,
        Origin = origin,
        Version = 1,
        CreatedAt = ctx.Now,
        CreatedBy = ctx.UserId,
        UpdatedAt = ctx.Now,
        UpdatedBy = ctx.UserId,
    };

    private JournalEntryDraft? InitializeDates(bool settled, DateOnly? competenceDate, DateOnly? dueDate, DateOnly? settlementDate, OperationContext ctx)
    {
        if (settled)
        {
            SettlementDate = BusinessDate.NotFuture(settlementDate ?? ctx.Today, ctx.Today, "settlementDate");
            DueDate = dueDate is { } d ? BusinessDate.InRange(d, "dueDate") : null;
            CompetenceDate = BusinessDate.InRange(competenceDate ?? SettlementDate.Value, "competenceDate");
            Status = TransactionStatus.Settled;
            return SettlementDraft();
        }

        if (settlementDate is not null)
        {
            throw new ValidationException(ErrorCodes.SettlementDateNotAllowed, "Movimentações previstas não têm data de liquidação.", "settlementDate");
        }

        if (dueDate is null)
        {
            throw new ValidationException(ErrorCodes.DueDateRequired, "Informe o vencimento da movimentação prevista.", "dueDate");
        }

        DueDate = BusinessDate.InRange(dueDate.Value, "dueDate");
        CompetenceDate = BusinessDate.InRange(competenceDate ?? DueDate.Value, "competenceDate");
        Status = TransactionStatus.Planned;
        return null;
    }

    private JournalEntryDraft SettlementDraft() => new(
        JournalEntryType.Settlement,
        SettlementDate!.Value,
        CompetenceDate,
        [new PostingDraft(DebitLedgerId, Amount), new PostingDraft(CreditLedgerId, -Amount)],
        TransactionId: Id);

    private void EnsureStatus(TransactionStatus expected)
    {
        if (Status != expected)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidStateTransition, "Operação não permitida no estado atual da movimentação.");
        }
    }

    private void Touch(OperationContext ctx)
    {
        Version++;
        UpdatedAt = ctx.Now;
        UpdatedBy = ctx.UserId;
    }

    private static string RequireReason(string? reason)
    {
        var r = reason?.Trim() ?? string.Empty;
        if (r.Length is < 3 or > 500)
        {
            throw new ValidationException(ErrorCodes.ReasonRequired, "Informe o motivo (3 a 500 caracteres).", "reason");
        }

        return r;
    }

    private static Money EnsureCurrency(Money m, Currency currency)
    {
        if (m.Currency != currency)
        {
            throw new ValidationException(ErrorCodes.CurrencyMismatch, "Moeda diferente da moeda do workspace.", "amount");
        }

        return m;
    }

    private static void EnsureAccountUsable(AccountRef account, Currency currency, string field)
    {
        if (!account.IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.AccountArchived, "A conta está arquivada.", field);
        }

        if (account.Currency != currency.Code)
        {
            throw new ValidationException(ErrorCodes.CurrencyMismatch, "Moeda da conta difere da moeda da movimentação.", field);
        }
    }

    private static void EnsureCategoryUsable(CategoryRef category, TransactionType type)
    {
        if (!category.IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.CategoryArchived, "A categoria está arquivada.", "categoryId");
        }

        var expected = type == TransactionType.Income ? CategoryKind.Income : CategoryKind.Expense;
        if (category.Kind != expected)
        {
            throw new BusinessRuleException(ErrorCodes.CategoryKindMismatch, "A categoria não é compatível com o tipo da movimentação.", "categoryId");
        }
    }
}
