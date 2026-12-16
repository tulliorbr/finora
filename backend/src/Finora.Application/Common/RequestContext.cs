using Finora.Domain.Common;
using Finora.Domain.Monetary;
using Finora.Domain.Workspaces;

namespace Finora.Application.Common;

/// <summary>Supplies the workspace used by the EF global query filter (ADR-0008).</summary>
public interface ITenantProvider
{
    Guid TenantWorkspaceId { get; }
}

/// <summary>Thrown when an operation needs a workspace and the request did not select one.</summary>
public sealed class WorkspaceRequiredException() : Exception("Selecione um workspace (cabeçalho Finora-Workspace-Id).");

/// <summary>Thrown when the caller is not authenticated.</summary>
public sealed class NotAuthenticatedException() : Exception("Autenticação necessária.");

/// <summary>
/// Per-request (or per-job) execution context: who, which workspace, which role (SPEC-016 BR-016-20).
/// Populated by the API middleware or by background jobs.
/// </summary>
public sealed class RequestContext : ITenantProvider
{
    private Guid? _userId;
    private WorkspaceInfo? _workspace;

    public bool IsAuthenticated => _userId is not null;

    public Guid UserId => _userId ?? throw new NotAuthenticatedException();

    public bool HasWorkspace => _workspace is not null;

    public WorkspaceInfo Workspace => _workspace ?? (WorkspaceNotFound ? throw new NotFoundException("Workspace") : throw new WorkspaceRequiredException());

    /// <summary>Header named a workspace the user is not a member of (AC-016-07): treated as NOT_FOUND.</summary>
    public bool WorkspaceNotFound { get; set; }

    public Guid WorkspaceId => Workspace.Id;

    public WorkspaceRole Role => Workspace.Role;

    public Currency Currency => Currency.FromCode(Workspace.Currency);

    public string? CorrelationId { get; set; }

    public Guid TenantWorkspaceId => _workspace?.Id ?? Guid.Empty;

    public void SetUser(Guid userId) => _userId = userId;

    public void SetWorkspace(WorkspaceInfo workspace) => _workspace = workspace;

    public void ClearWorkspace() => _workspace = null;

    /// <summary>Copies identity/tenant into a child DI scope (parallel GraphQL resolvers, background work).</summary>
    public void CopyFrom(RequestContext other)
    {
        _userId = other._userId;
        _workspace = other._workspace;
        WorkspaceNotFound = other.WorkspaceNotFound;
        CorrelationId = other.CorrelationId;
    }

    public void Require(Permission permission)
    {
        if (!Role.Has(permission))
        {
            throw new ForbiddenException();
        }
    }
}

public sealed record WorkspaceInfo(Guid Id, string Name, string Currency, string TimeZone, WorkspaceRole Role);

/// <summary>"Today" in the workspace time zone (BR-011-42), never the server's.</summary>
public sealed class WorkspaceClock(TimeProvider time)
{
    public DateTimeOffset Now => time.GetUtcNow();

    public DateOnly Today(string timeZone)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), tz).DateTime);
    }
}
