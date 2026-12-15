namespace Finora.Application.Imports;

public enum ImportStatus
{
    Uploaded,
    Parsed,
    Validating,
    PreviewReady,
    Importing,
    Completed,
    Failed,
    Expired,
    Cancelled,
}

public enum ImportRowClassification
{
    New,
    Duplicate,
    PossibleDuplicate,
    Invalid,
}

/// <summary>Import batch (SPEC-014 §3).</summary>
public sealed class ImportBatch
{
    public static readonly TimeSpan PreviewLifetime = TimeSpan.FromDays(7);

    public Guid Id { get; set; }

    public Guid WorkspaceId { get; set; }

    public Guid AccountId { get; set; }

    public ImportStatus Status { get; set; }

    public string FileName { get; set; } = string.Empty;

    public byte[]? FileContent { get; set; }

    /// <summary>JSON of <see cref="CsvDetection"/>.</summary>
    public string? Detected { get; set; }

    /// <summary>JSON of <see cref="ImportMapping"/>.</summary>
    public string? Mapping { get; set; }

    /// <summary>JSON with header and a sample of the first rows (for the mapping UI).</summary>
    public string? Sample { get; set; }

    public string? Error { get; set; }

    public int RowCount { get; set; }

    public int ImportedCount { get; set; }

    public Guid CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public int Version { get; set; } = 1;
}

public sealed class ImportRow
{
    public Guid Id { get; set; }

    public Guid WorkspaceId { get; set; }

    public Guid BatchId { get; set; }

    public int LineNumber { get; set; }

    public string Raw { get; set; } = "[]";

    public DateOnly? Date { get; set; }

    public decimal? Amount { get; set; }

    public string? Description { get; set; }

    public string? ExternalId { get; set; }

    public string? Fingerprint { get; set; }

    public ImportRowClassification Classification { get; set; }

    public bool Include { get; set; }

    public Guid? CategoryId { get; set; }

    public string? Error { get; set; }

    public Guid? MatchedTransactionId { get; set; }
}

public sealed class ImportProfile
{
    public Guid Id { get; set; }

    public Guid WorkspaceId { get; set; }

    public Guid AccountId { get; set; }

    public string HeaderSignature { get; set; } = string.Empty;

    public string Mapping { get; set; } = "{}";
}
