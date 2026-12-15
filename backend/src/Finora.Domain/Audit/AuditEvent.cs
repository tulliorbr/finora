using Finora.Domain.Common;

namespace Finora.Domain.Audit;

/// <summary>Append-only audit record (BR-011-70).</summary>
public sealed class AuditEvent
{
    private AuditEvent()
    {
        Operation = string.Empty;
        EntityType = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid ActorUserId { get; private set; }

    public string Operation { get; private set; }

    public string EntityType { get; private set; }

    public Guid EntityId { get; private set; }

    /// <summary>JSON with before/after of non-sensitive fields.</summary>
    public string? Changes { get; private set; }

    public string? CorrelationId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static AuditEvent Create(Guid workspaceId, Guid actor, string operation, string entityType, Guid entityId, string? changes, string? correlationId, DateTimeOffset now) => new()
    {
        Id = Ids.New(),
        WorkspaceId = workspaceId,
        ActorUserId = actor,
        Operation = operation,
        EntityType = entityType,
        EntityId = entityId,
        Changes = changes,
        CorrelationId = correlationId,
        OccurredAt = now,
    };
}
