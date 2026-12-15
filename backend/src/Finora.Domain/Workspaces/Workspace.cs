using Finora.Domain.Common;
using Finora.Domain.Monetary;

namespace Finora.Domain.Workspaces;

public enum WorkspaceRole
{
    Owner,
    Admin,
    Editor,
    Viewer,
}

/// <summary>Permissions from the matrix in SPEC-016 §4.</summary>
public enum Permission
{
    Read,
    WriteTransactions,
    ManageCategories,
    ManageAccounts,
    ManageMembers,
    ManageOwners,
    ManageWorkspace,
    ViewMemberEmails,
}

public static class RolePermissions
{
    public static bool Has(this WorkspaceRole role, Permission permission) => permission switch
    {
        Permission.Read => true,
        Permission.WriteTransactions or Permission.ManageCategories => role is WorkspaceRole.Owner or WorkspaceRole.Admin or WorkspaceRole.Editor,
        Permission.ManageAccounts or Permission.ManageMembers or Permission.ManageWorkspace or Permission.ViewMemberEmails => role is WorkspaceRole.Owner or WorkspaceRole.Admin,
        Permission.ManageOwners => role is WorkspaceRole.Owner,
        _ => false,
    };
}

public sealed class Workspace
{
    public const string DefaultTimeZone = "America/Sao_Paulo";

    private Workspace()
    {
        Name = string.Empty;
        Currency = string.Empty;
        TimeZone = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string Currency { get; private set; }

    public string TimeZone { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public int Version { get; private set; }

    public Currency CurrencyInfo => Monetary.Currency.FromCode(Currency);

    public static Workspace Create(string name, string? currency, string? timeZone, DateTimeOffset now) => new()
    {
        Id = Ids.New(),
        Name = Guard.Text(name, "name", 1, 80),
        Currency = Monetary.Currency.FromCode(currency ?? "BRL").Code,
        TimeZone = ValidateTimeZone(timeZone ?? DefaultTimeZone),
        CreatedAt = now,
        Version = 1,
    };

    public void Update(string? name, string? timeZone, string? currency, bool hasEntries)
    {
        if (name is not null)
        {
            Name = Guard.Text(name, "name", 1, 80);
        }

        if (timeZone is not null)
        {
            TimeZone = ValidateTimeZone(timeZone);
        }

        if (currency is not null && !string.Equals(currency, Currency, StringComparison.OrdinalIgnoreCase))
        {
            if (hasEntries)
            {
                throw new BusinessRuleException(ErrorCodes.WorkspaceCurrencyLocked, "A moeda não pode ser alterada após o primeiro lançamento.", "currency");
            }

            Currency = Monetary.Currency.FromCode(currency).Code;
        }

        Version++;
    }

    public static string ValidateTimeZone(string tz)
    {
        try
        {
            var info = TimeZoneInfo.FindSystemTimeZoneById(tz);
            return TimeZoneInfo.TryConvertWindowsIdToIanaId(info.Id, out var iana) ? iana : info.Id;
        }
        catch (TimeZoneNotFoundException)
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Fuso horário inválido (use um identificador IANA).", "timeZone");
        }
    }
}

public sealed class Membership
{
    private Membership()
    {
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid UserId { get; private set; }

    public WorkspaceRole Role { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public int Version { get; private set; }

    public static Membership Create(Guid workspaceId, Guid userId, WorkspaceRole role, DateTimeOffset now) => new()
    {
        Id = Ids.New(),
        WorkspaceId = workspaceId,
        UserId = userId,
        Role = role,
        CreatedAt = now,
        Version = 1,
    };

    public void ChangeRole(WorkspaceRole role)
    {
        Role = role;
        Version++;
    }
}

public sealed class Invitation
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private Invitation()
    {
        TokenHash = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string TokenHash { get; private set; }

    public WorkspaceRole Role { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? AcceptedAt { get; private set; }

    public Guid? AcceptedBy { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public static Invitation Create(Guid workspaceId, string tokenHash, WorkspaceRole role, Guid createdBy, DateTimeOffset now) => new()
    {
        Id = Ids.New(),
        WorkspaceId = workspaceId,
        TokenHash = tokenHash,
        Role = role,
        CreatedAt = now,
        CreatedBy = createdBy,
        ExpiresAt = now + Lifetime,
    };

    public bool IsUsable(DateTimeOffset now) => AcceptedAt is null && RevokedAt is null && now < ExpiresAt;

    public void Accept(Guid userId, DateTimeOffset now)
    {
        if (!IsUsable(now))
        {
            throw new BusinessRuleException(ErrorCodes.InvitationInvalid, "Convite inválido, expirado ou já utilizado.");
        }

        AcceptedAt = now;
        AcceptedBy = userId;
    }

    public void Revoke(DateTimeOffset now)
    {
        if (AcceptedAt is null && RevokedAt is null)
        {
            RevokedAt = now;
        }
    }
}
