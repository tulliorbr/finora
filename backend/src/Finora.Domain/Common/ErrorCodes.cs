namespace Finora.Domain.Common;

/// <summary>Stable error codes referenced by the specs (SPEC-007..016).</summary>
public static class ErrorCodes
{
    // SPEC-011
    public const string InvalidMoneyScale = "INVALID_MONEY_SCALE";
    public const string AmountOutOfRange = "AMOUNT_OUT_OF_RANGE";
    public const string CurrencyMismatch = "CURRENCY_MISMATCH";
    public const string DateInFuture = "DATE_IN_FUTURE";
    public const string DateOutOfRange = "DATE_OUT_OF_RANGE";
    public const string ConcurrencyConflict = "CONCURRENCY_CONFLICT";
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
    public const string LedgerInvariantViolation = "LEDGER_INVARIANT_VIOLATION";
    public const string NotFound = "NOT_FOUND";
    public const string InvalidLength = "INVALID_LENGTH";
    public const string InvalidValue = "INVALID_VALUE";
    public const string LimitExceeded = "LIMIT_EXCEEDED";
    public const string PageSizeExceeded = "PAGE_SIZE_EXCEEDED";
    public const string PeriodTooLong = "PERIOD_TOO_LONG";
    public const string InvalidPeriod = "INVALID_PERIOD";

    // SPEC-007
    public const string AccountNameTaken = "ACCOUNT_NAME_TAKEN";
    public const string AccountBalanceNotZero = "ACCOUNT_BALANCE_NOT_ZERO";
    public const string AccountHasPlannedTransactions = "ACCOUNT_HAS_PLANNED_TRANSACTIONS";
    public const string AccountHasActiveSeries = "ACCOUNT_HAS_ACTIVE_SERIES";
    public const string AccountTypeChangeNotAllowed = "ACCOUNT_TYPE_CHANGE_NOT_ALLOWED";
    public const string OpeningDateAfterTransactions = "OPENING_DATE_AFTER_TRANSACTIONS";
    public const string AccountArchived = "ACCOUNT_ARCHIVED";
    public const string AlreadyArchived = "ALREADY_ARCHIVED";
    public const string NotArchived = "NOT_ARCHIVED";

    // SPEC-008
    public const string CategoryMaxDepth = "CATEGORY_MAX_DEPTH";
    public const string CategoryKindMismatch = "CATEGORY_KIND_MISMATCH";
    public const string CategoryNameTaken = "CATEGORY_NAME_TAKEN";
    public const string CategoryKindChangeNotAllowed = "CATEGORY_KIND_CHANGE_NOT_ALLOWED";
    public const string CategoryInUse = "CATEGORY_IN_USE";
    public const string ParentArchived = "PARENT_ARCHIVED";
    public const string CategoryArchived = "CATEGORY_ARCHIVED";

    // SPEC-009
    public const string CategoryRequired = "CATEGORY_REQUIRED";
    public const string InvalidStateTransition = "INVALID_STATE_TRANSITION";
    public const string FieldRequiresAdjustment = "FIELD_REQUIRES_ADJUSTMENT";
    public const string DueDateRequired = "DUE_DATE_REQUIRED";
    public const string SettlementDateNotAllowed = "SETTLEMENT_DATE_NOT_ALLOWED";
    public const string InvalidRecurrenceRule = "INVALID_RECURRENCE_RULE";

    // SPEC-010
    public const string SameAccountTransfer = "SAME_ACCOUNT_TRANSFER";
    public const string ReversalExceedsRemaining = "REVERSAL_EXCEEDS_REMAINING";
    public const string PartialReversalNotAllowed = "PARTIAL_REVERSAL_NOT_ALLOWED";
    public const string InvalidReversalDate = "INVALID_REVERSAL_DATE";
    public const string AdjustmentNotAllowed = "ADJUSTMENT_NOT_ALLOWED";
    public const string NoChanges = "NO_CHANGES";
    public const string ReasonRequired = "REASON_REQUIRED";

    // SPEC-014
    public const string FileTooLarge = "FILE_TOO_LARGE";
    public const string TooManyRows = "TOO_MANY_ROWS";
    public const string InvalidFile = "INVALID_FILE";
    public const string InvalidMapping = "INVALID_MAPPING";
    public const string InvalidImportState = "INVALID_IMPORT_STATE";
    public const string ImportRowNotIncludable = "IMPORT_ROW_NOT_INCLUDABLE";
    public const string WebhookSignatureInvalid = "WEBHOOK_SIGNATURE_INVALID";

    // SPEC-015
    public const string GranularityNotAllowed = "GRANULARITY_NOT_ALLOWED";
    public const string ExportTooLarge = "EXPORT_TOO_LARGE";

    // SPEC-016
    public const string LastOwner = "LAST_OWNER";
    public const string AlreadyMember = "ALREADY_MEMBER";
    public const string InvitationInvalid = "INVITATION_INVALID";
    public const string WorkspaceCurrencyLocked = "WORKSPACE_CURRENCY_LOCKED";
}
