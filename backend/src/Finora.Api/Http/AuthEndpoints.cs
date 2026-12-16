using System.Security.Claims;
using Finora.Application.Common;
using Finora.Application.Workspaces;
using Finora.Infrastructure.Identity;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Finora.Api.Http;

public sealed record RegisterRequest(string? DisplayName, string? Email, string? Password);

public sealed record LoginRequest(string? Email, string? Password, bool RememberMe = false);

public sealed record MeResponse(Guid Id, string DisplayName, string Email);

/// <summary>REST auth endpoints (SPEC-013, SPEC-016 BR-016-01..05).</summary>
public static class AuthEndpoints
{
    public const string AntiforgeryHeader = "X-CSRF-TOKEN";

    /// <summary>Small local deny-list; the production list (top 100k) is a documented follow-up (docs/execution-log.md).</summary>
    private static readonly HashSet<string> CommonPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "123456789012", "1234567890123", "password1234", "senha1234567", "qwertyuiopas", "aaaaaaaaaaaa",
        "111111111111", "000000000000", "abcdefghijkl", "iloveyou1234", "passwordpassword", "senhasenha12",
        "123123123123", "abc123abc123", "qwerty123456", "admin1234567", "welcome12345", "letmein12345",
        "brasil123456", "flamengo1234", "corinthians1", "palmeiras123", "mudar1234567", "trocar123456",
    };

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        // NFR-SEC-03: the strict per-IP "auth" limit applies to credential endpoints (register/login) only;
        // session plumbing (antiforgery, me, logout) is called on every SPA load and uses the general limit.
        var g = app.MapGroup("/api/auth").RequireRateLimiting(RateLimits.Api);

        g.MapGet("/antiforgery", (HttpContext http, IAntiforgery af) =>
        {
            var tokens = af.GetAndStoreTokens(http);
            return Results.Ok(new { token = tokens.RequestToken, headerName = AntiforgeryHeader });
        });

        g.MapPost("/register", RegisterAsync).AddEndpointFilter<AntiforgeryFilter>().RequireRateLimiting(RateLimits.Auth);
        g.MapPost("/login", LoginAsync).AddEndpointFilter<AntiforgeryFilter>().RequireRateLimiting(RateLimits.Auth);
        g.MapPost("/logout", async (SignInManager<AppUser> signIn, UserManager<AppUser> users, HttpContext http) =>
        {
            if (await users.GetUserAsync(http.User) is { } user)
            {
                await users.UpdateSecurityStampAsync(user); // invalidates other cookies of this user (BR-016-03)
            }

            await signIn.SignOutAsync();
            return Results.NoContent();
        }).AddEndpointFilter<AntiforgeryFilter>();

        g.MapGet("/me", async (UserManager<AppUser> users, HttpContext http) =>
            await users.GetUserAsync(http.User) is { } u
                ? Results.Ok(new MeResponse(u.Id, u.DisplayName, u.Email!))
                : Results.Problem(statusCode: 401, title: "Autenticação necessária.", extensions: new Dictionary<string, object?> { ["code"] = "AUTH_NOT_AUTHENTICATED" }));
    }

    private static async Task<IResult> RegisterAsync(RegisterRequest req, UserManager<AppUser> users, FinoraDbContext db, WorkspaceService workspaces, RequestContext ctx, TimeProvider time, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var name = req.DisplayName?.Trim() ?? string.Empty;
        var email = req.Email?.Trim() ?? string.Empty;
        var password = req.Password ?? string.Empty;
        if (name.Length is < 1 or > 100)
        {
            errors["displayName"] = ["Informe um nome de 1 a 100 caracteres."];
        }

        if (email.Length is < 3 or > 254 || !email.Contains('@', StringComparison.Ordinal))
        {
            errors["email"] = ["E-mail inválido."];
        }

        if (password.Length is < 12 or > 128)
        {
            errors["password"] = ["A senha deve ter entre 12 e 128 caracteres."];
        }
        else if (CommonPasswords.Contains(password) || (email.Length > 0 && password.Contains(email.Split('@')[0], StringComparison.OrdinalIgnoreCase)))
        {
            errors["password"] = ["Senha muito comum ou baseada no e-mail."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors, title: "Dados inválidos.", extensions: new Dictionary<string, object?> { ["code"] = "VALIDATION_ERROR" });
        }

        // BR-016-02: identical response whether or not the e-mail exists (no enumeration).
        if (await users.FindByEmailAsync(email) is not null)
        {
            await Task.Delay(Random.Shared.Next(80, 160), ct);
            return Results.Accepted(value: new { status = "ok" });
        }

        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var user = new AppUser { Id = Guid.CreateVersion7(), UserName = email, Email = email, DisplayName = name, CreatedAt = time.GetUtcNow() };
            var result = await users.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                await tx.RollbackAsync(ct);
                return;
            }

            ctx.SetUser(user.Id);
            await workspaces.CreateWorkspaceAsync(user.Id, $"Finanças de {name}", null, null, ct, ownTransaction: false);
            await tx.CommitAsync(ct);
        });

        return Results.Accepted(value: new { status = "ok" });
    }

    private static async Task<IResult> LoginAsync(LoginRequest req, SignInManager<AppUser> signIn, UserManager<AppUser> users)
    {
        var invalid = Results.Problem(statusCode: 401, title: "E-mail ou senha inválidos.", extensions: new Dictionary<string, object?> { ["code"] = "AUTH_INVALID_CREDENTIALS" });
        if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrEmpty(req.Password))
        {
            return invalid;
        }

        var user = await users.FindByEmailAsync(req.Email.Trim());
        if (user is null)
        {
            return invalid;
        }

        var result = await signIn.PasswordSignInAsync(user, req.Password, req.RememberMe, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            // Same generic message plus a distinct code so the UI can suggest waiting (BR-016-02).
            return Results.Problem(statusCode: 401, title: "E-mail ou senha inválidos.", extensions: new Dictionary<string, object?> { ["code"] = "AUTH_LOCKED_OUT" });
        }

        return result.Succeeded ? Results.Ok(new MeResponse(user.Id, user.DisplayName, user.Email!)) : invalid;
    }
}

/// <summary>Validates the antiforgery token on state-changing REST endpoints (BR-016-04).</summary>
public sealed class AntiforgeryFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (!await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            return Results.Problem(statusCode: 400, title: "Token antiforgery ausente ou inválido.", extensions: new Dictionary<string, object?> { ["code"] = "CSRF_INVALID" });
        }

        return await next(context);
    }
}

/// <summary>Resolves user + active workspace for every request (SPEC-016 BR-016-20, AC-016-07).</summary>
public sealed class RequestContextMiddleware(RequestDelegate next)
{
    public const string WorkspaceHeader = "Finora-Workspace-Id";

    public async Task InvokeAsync(HttpContext http, RequestContext ctx, WorkspaceService workspaces)
    {
        ctx.CorrelationId = System.Diagnostics.Activity.Current?.TraceId.ToString() ?? http.TraceIdentifier;
        if (http.User.Identity?.IsAuthenticated == true && Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            ctx.SetUser(userId);
            if (http.Request.Headers.TryGetValue(WorkspaceHeader, out var raw))
            {
                if (Guid.TryParse(raw.ToString(), out var wsId) && await workspaces.ResolveAsync(userId, wsId, http.RequestAborted) is { } info)
                {
                    ctx.SetWorkspace(info);
                }
                else
                {
                    ctx.WorkspaceNotFound = true;
                }
            }
        }

        http.Response.Headers["X-Correlation-Id"] = ctx.CorrelationId;
        await next(http);
    }
}
