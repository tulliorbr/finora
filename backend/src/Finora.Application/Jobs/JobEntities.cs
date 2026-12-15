namespace Finora.Application.Jobs;

public enum JobStatus
{
    Pending,
    Running,
    Succeeded,
    Failed,
}

/// <summary>Job queue row (ADR-0009). Claimed with FOR UPDATE SKIP LOCKED.</summary>
public sealed class BackgroundJob
{
    public const int MaxAttempts = 3;

    public Guid Id { get; set; }

    public Guid? WorkspaceId { get; set; }

    public Guid? UserId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Payload { get; set; } = "{}";

    public JobStatus Status { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset RunAfter { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>Webhook deduplication (NFR-SEC-10).</summary>
public sealed class WebhookEvent
{
    public string Provider { get; set; } = string.Empty;

    public string EventId { get; set; } = string.Empty;

    public DateTimeOffset ReceivedAt { get; set; }

    public string Payload { get; set; } = "{}";

    public string Status { get; set; } = "RECEIVED";

    public Guid? TransactionId { get; set; }
}
