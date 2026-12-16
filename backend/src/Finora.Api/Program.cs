using Finora.Api.GraphQL;
using Finora.Api.Http;
using Finora.Application.Common;
using Finora.Infrastructure;
using Finora.Infrastructure.Identity;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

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
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "__Host-finora";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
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
    o.Cookie.Name = "__Host-finora-af";
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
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

var app = builder.Build();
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

public partial class Program;

internal static class OtelExtensions
{
    public static T ConfigureIf<T>(this T builder, bool condition, Func<T, T> configure) => condition ? configure(builder) : builder;
}
