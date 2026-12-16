using System.Security.Claims;
using System.Threading.RateLimiting;
using Finora.Application.Common;
using Finora.Domain.Common;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Finora.Api.Http;

/// <summary>Rate limiting policies (NFR-SEC-03).</summary>
public static class RateLimits
{
    public const string Auth = "auth";
    public const string Api = "api";
    public const string Upload = "upload";
    public const string Webhook = "webhook";

    public static IServiceCollection AddFinoraRateLimits(this IServiceCollection services, IConfiguration config)
    {
        var scale = config.GetValue("RateLimits:Scale", 1); // tests/E2E may raise limits
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = async (ctx, ct) =>
            {
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
                {
                    ctx.HttpContext.Response.Headers.RetryAfter = ((int)retry.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                await ctx.HttpContext.Response.WriteAsJsonAsync(new { title = "Muitas requisições. Tente novamente em instantes.", code = "RATE_LIMITED" }, ct);
            };
            o.AddPolicy(Auth, http => Fixed("auth:" + Ip(http), 10 * scale, TimeSpan.FromMinutes(1)));
            o.AddPolicy(Api, http => Fixed("api:" + User(http), 300 * scale, TimeSpan.FromMinutes(1)));
            o.AddPolicy(Upload, http => Fixed("upload:" + User(http), 10 * scale, TimeSpan.FromHours(1)));
            o.AddPolicy(Webhook, http => Fixed("webhook:" + Ip(http), 120 * scale, TimeSpan.FromMinutes(1)));
        });
        return services;
    }

    private static RateLimitPartition<string> Fixed(string key, int limit, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window, QueueLimit = 0 });

    private static string Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static string User(HttpContext http) => http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? Ip(http);
}

/// <summary>Maps exceptions thrown by REST endpoints to ProblemDetails with stable codes (SPEC-013 §3).</summary>
public sealed class ProblemMapping(ILogger<ProblemMapping> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var (status, code, title, field) = exception switch
        {
            ValidationException e => (400, e.Code, e.Message, (string?)e.Field),
            NotFoundException e => (404, e.Code, e.Message, e.Field),
            ForbiddenException e => (403, "FORBIDDEN", e.Message, (string?)null),
            ConcurrencyConflictException e => (409, e.Code, e.Message, e.Field),
            IdempotencyKeyReusedException e => (409, e.Code, e.Message, null),
            BusinessRuleException e => (422, e.Code, e.Message, e.Field),
            NotAuthenticatedException => (401, "AUTH_NOT_AUTHENTICATED", "Autenticação necessária.", (string?)null),
            WorkspaceRequiredException e => (400, "WORKSPACE_REQUIRED", e.Message, null),
            BadHttpRequestException e => (e.StatusCode, "BAD_REQUEST", "Requisição inválida.", null),
            _ => (500, "INTERNAL_ERROR", "Erro interno. Informe o identificador de rastreamento.", null),
        };
        if (status == 500)
        {
            logger.LogError(exception, "Unhandled REST error");
        }

        http.Response.StatusCode = status;
        await http.Response.WriteAsJsonAsync(new { title, status, code, field, traceId = System.Diagnostics.Activity.Current?.TraceId.ToString() }, ct);
        return true;
    }
}

/// <summary>CSRF hardening for /graphql (BR-016-04, AC-016-12).</summary>
public sealed class GraphQLCsrfMiddleware(RequestDelegate next, IHostEnvironment env)
{
    public async Task InvokeAsync(HttpContext http)
    {
        if (http.Request.Path.StartsWithSegments("/graphql"))
        {
            var isIde = env.IsDevelopment() && HttpMethods.IsGet(http.Request.Method) && http.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.Ordinal);
            if (!isIde)
            {
                var ct = http.Request.ContentType ?? string.Empty;
                var hasPreflight = http.Request.Headers.ContainsKey("GraphQL-Preflight") || http.Request.Headers.ContainsKey("X-Requested-With");
                if (!HttpMethods.IsPost(http.Request.Method) || !ct.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) || !hasPreflight)
                {
                    http.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await http.Response.WriteAsJsonAsync(new { errors = new[] { new { message = "Requisição GraphQL rejeitada: use POST application/json com cabeçalho GraphQL-Preflight.", extensions = new { code = "CSRF_REJECTED" } } } });
                    return;
                }
            }
        }

        await next(http);
    }
}

public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext http)
    {
        var h = http.Response.Headers;
        h.XContentTypeOptions = "nosniff";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        h["X-Frame-Options"] = "DENY";
        h.ContentSecurityPolicy = "frame-ancestors 'none'";
        return next(http);
    }
}

public sealed class DatabaseHealthCheck(FinoraDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("database unreachable");
}
