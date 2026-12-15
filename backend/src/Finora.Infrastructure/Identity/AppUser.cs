using Microsoft.AspNetCore.Identity;

namespace Finora.Infrastructure.Identity;

/// <summary>ASP.NET Core Identity user (ADR-0007). Minimal personal data (NFR-SEC-12).</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}
