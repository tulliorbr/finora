using Finora.Api.GraphQL;
using Finora.Api.Http;
using Finora.Application.Common;
using Finora.Infrastructure;
using Finora.Infrastructure.Identity;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

// Container HEALTHCHECK without curl in the image: `dotnet Finora.Api.dll --healthcheck`.
if (args.Contains("--healthcheck"))
{
    using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
    try
    {
        var port = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS") ?? "8080";
        using var res = await probe.GetAsync(new Uri($"http://127.0.0.1:{port}/health/live"));
        return res.IsSuccessStatusCode ? 0 : 1;
    }
    catch (HttpRequestException)
    {
        return 1;
    }
    catch (TaskCanceledException)
    {
        return 1;
    }
}

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var isDev = builder.Environment.IsDevelopment();

// ---------------- logging (structured, no sensitive data — NFR-SEC-07) ----------------
if (!isDev)
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o => o.IncludeScopes = true);
}

// ---------------- core services ----------------
var connectionString = config.GetConnectionString("Finora") ?? throw new InvalidOperationException("ConnectionStrings:Finora não configurada.");
builder.Services.AddFinoraInfrastructure(connectionString);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProblemMapping>();
builder.Services.AddFinoraRateLimits(config);
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
if (config.GetValue("Jobs:Enabled", true))
{
    builder.Services.AddHostedService<JobWorker>();
}

builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 10 * 1024 * 1024);

// ---------------- identity & cookies (ADR-0007, BR-016-01..03) ----------------
builder.Services
    .AddIdentityCore<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 12;
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequiredUniqueChars = 1;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
        o.SignIn.RequireConfirmedEmail = false;
    })
    .AddEntityFrameworkStores<FinoraDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();
// Local HTTP only (dev server, docker compose on localhost): never allowed in Production, where TLS is mandatory.
var insecureTransport = config.GetValue("Security:AllowInsecureTransport", false);
if (insecureTransport && builder.Environment.IsProduction())
{
    throw new InvalidOperationException("Security:AllowInsecureTransport não pode ser usado em Production.");
}

var cookiePolicy = insecureTransport ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
var cookiePrefix = insecureTransport ? "finora" : "__Host-finora"; // __Host- requires Secure

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = cookiePrefix;
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = cookiePolicy;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.Path = "/";
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = AuthEndpoints.AntiforgeryHeader;
    o.Cookie.Name = $"{cookiePrefix}-af";
    o.Cookie.SecurePolicy = cookiePolicy;
    o.Cookie.SameSite = SameSiteMode.Strict;
});

var origins = config.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowCredentials().AllowAnyHeader().WithMethods("GET", "POST")));

// ---------------- GraphQL (SPEC-012) ----------------
builder.Services
    .AddGraphQLServer()
    .AddQueryType<Query>()
    .AddMutationType<Mutation>()
    .AddTypeExtension<ImportQueries>()
    .AddTypeExtension<ImportMutations>()
    .AddMutationConventions(applyToAllMutations: true)
    .AddErrorInterfaceType<IFinoraError>()
    .AddType<DecimalStringType>()
    .BindRuntimeType<decimal, DecimalStringType>()
    .AddTypes(
        typeof(FinancialAccountType), typeof(CategoryType), typeof(TransactionObjectType), typeof(RecurringSeriesType),
        typeof(MembershipViewType), typeof(MemberViewType), typeof(StatementSummaryType), typeof(StatementLineType),
        typeof(ResultTotalsType), typeof(MonthPointType), typeof(CategoryShareType), typeof(CashFlowBucketType),
        typeof(MetricComparisonType), typeof(CategoryComparisonType), typeof(OpenItemsType), typeof(ConsolidatedBalanceType),
        typeof(AccountBalanceLineType), typeof(DashboardSummaryType), typeof(FinancialReportType), typeof(ImportBatchType), typeof(ImportRowType))
    .AddDataLoader<AccountByIdDataLoader>()
    .AddDataLoader<CategoryByIdDataLoader>()
    .AddDataLoader<SeriesByIdDataLoader>()
    .AddDataLoader<BalanceByLedgerDataLoader>()
    .AddDataLoader<UserByIdDataLoader>()
    .AddErrorFilter<FinoraErrorFilter>()
    .AddMaxExecutionDepthRule(10, skipIntrospectionFields: true)
    .ModifyCostOptions(o =>
    {
        o.MaxFieldCost = 5000;
        o.MaxTypeCost = 5000;
        o.EnforceCostLimits = true;
    })
    .ModifyPagingOptions(o =>
    {
        o.DefaultPageSize = PageRequest.DefaultSize;
        o.MaxPageSize = PageRequest.MaxSize;
        o.IncludeTotalCount = false;
        o.RequirePagingBoundaries = false;
        o.AllowBackwardPagination = true;
    })
    .ModifyRequestOptions(o => o.IncludeExceptionDetails = false)
    .DisableIntrospection(!isDev)
    .AddInstrumentation();

// ---------------- observability (SPEC-017) ----------------
var otlp = !string.IsNullOrEmpty(config["OTEL_EXPORTER_OTLP_ENDPOINT"]);
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("finora-api"))
    .WithTracing(t => t
        .AddAspNetCoreInstrumentation(o => o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health"))
        .AddHttpClientInstrumentation()
        .AddNpgsql()
        .AddSource("HotChocolate.Diagnostics")
        .ConfigureIf(otlp, x => x.AddOtlpExporter()))
    .WithMetrics(m => m
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation()
        .AddMeter(FinoraMetrics.MeterName)
        .ConfigureIf(otlp, x => x.AddOtlpExporter()));

// Behind a reverse proxy (nginx/Caddy) the client IP comes from X-Forwarded-For; only trust it when configured.
if (config.GetValue("ForwardedHeaders:Enabled", false))
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.ForwardLimit = 1;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
        foreach (var cidr in config.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
        {
            o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(cidr));
        }
    });
}

var app = builder.Build();

if (config.GetValue("ForwardedHeaders:Enabled", false))
{
    app.UseForwardedHeaders();
}

FinoraErrorFilter.Logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger<FinoraErrorFilter>();

if (config.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<FinoraDbContext>().Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<RequestContextMiddleware>();
app.UseAuthorization();
app.UseMiddleware<GraphQLCsrfMiddleware>();

app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready") });
app.MapAuthEndpoints();
app.MapExportEndpoints();
app.MapIntegrationEndpoints();
app.MapGraphQL().RequireAuthorization().RequireRateLimiting(RateLimits.Api);

await app.RunAsync();
return 0;

public partial class Program;

internal static class OtelExtensions
{
    public static T ConfigureIf<T>(this T builder, bool condition, Func<T, T> configure) => condition ? configure(builder) : builder;
}
