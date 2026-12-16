using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Application.Imports;
using Finora.Application.Jobs;
using Finora.Application.Transactions;
using Finora.Application.Workspaces;
using Finora.Domain.Categories;
using Finora.Domain.Common;
using Finora.Domain.Transactions;
using Microsoft.EntityFrameworkCore;
using ErrorCodes = Finora.Domain.Common.ErrorCodes;

namespace Finora.Api.Http;

/// <summary>Upload (SPEC-014 BR-014-01) and simulated bank webhook (SPEC-013 §3).</summary>
public static class IntegrationEndpoints
{
    public const string SandboxProvider = "sandbox-bank";
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public static void MapIntegrationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/imports", async (HttpContext http, ImportService imports, CancellationToken ct) =>
        {
            if (http.Request.ContentLength > CsvParsing.MaxBytes + 64 * 1024)
            {
                return Results.Problem(statusCode: 413, title: "Arquivo maior que 5 MB.", extensions: new Dictionary<string, object?> { ["code"] = ErrorCodes.FileTooLarge });
            }

            var form = await http.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null || !Guid.TryParse(form["accountId"], out var accountId))
            {
                return Results.Problem(statusCode: 400, title: "Envie os campos file e accountId.", extensions: new Dictionary<string, object?> { ["code"] = ErrorCodes.InvalidValue });
            }

            if (file.Length > CsvParsing.MaxBytes)
            {
                return Results.Problem(statusCode: 413, title: "Arquivo maior que 5 MB.", extensions: new Dictionary<string, object?> { ["code"] = ErrorCodes.FileTooLarge });
            }

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var id = await imports.UploadAsync(accountId, file.FileName, ms.ToArray(), ct);
            return Results.Accepted($"/api/imports/{id}", new { importId = id });
        })
        .RequireAuthorization()
        .RequireRateLimiting(RateLimits.Upload)
        .AddEndpointFilter<AntiforgeryFilter>()
        .DisableAntiforgery(); // validated by AntiforgeryFilter (header token), not the form-binding middleware

        app.MapPost("/api/webhooks/sandbox-bank", HandleSandboxAsync).RequireRateLimiting(RateLimits.Webhook);
    }

    public sealed record SandboxEvent(string Type, Guid WorkspaceId, Guid AccountId, string ExternalId, DateOnly Date, string Amount, string Description);

    /// <summary>
    /// SIMULATED provider. Verifies <c>Finora-Signature: t=..,v1=hex(HMAC-SHA256(secret, "t.body"))</c> within ±5 min,
    /// dedups by (provider, event id) and creates a settled transaction (origin INTEGRATION).
    /// </summary>
    private static async Task<IResult> HandleSandboxAsync(HttpContext http, IConfiguration config, TimeProvider time, IServiceScopeFactory scopes, ILoggerFactory loggers, CancellationToken ct)
    {
        var log = loggers.CreateLogger("Webhooks");
        var secret = config["Webhooks:SandboxBank:Secret"];
        if (string.IsNullOrEmpty(secret))
        {
            return Results.NotFound();
        }

        using var reader = new StreamReader(http.Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);
        if (body.Length > 64 * 1024 || !Verify(http.Request.Headers["Finora-Signature"].ToString(), body, secret, time.GetUtcNow()))
        {
            log.LogWarning("Rejected webhook: invalid signature");
            return Unauthorized();
        }

        var eventId = http.Request.Headers["Finora-Event-Id"].ToString();
        if (eventId.Length is 0 or > 128)
        {
            return Results.Problem(statusCode: 400, title: "Finora-Event-Id ausente.", extensions: new Dictionary<string, object?> { ["code"] = ErrorCodes.InvalidValue });
        }

        SandboxEvent? evt;
        try
        {
            evt = JsonSerializer.Deserialize<SandboxEvent>(body, WebJson);
        }
        catch (JsonException)
        {
            evt = null;
        }

        if (evt is null || evt.Type != "transaction.posted" || !Domain.Monetary.Money.TryParseDecimal(evt.Amount, out var amount) || amount == 0m
            || string.IsNullOrWhiteSpace(evt.ExternalId) || evt.ExternalId.Length > 100)
        {
            return Results.Problem(statusCode: 400, title: "Evento não suportado.", extensions: new Dictionary<string, object?> { ["code"] = ErrorCodes.InvalidValue });
        }

        await using var scope = scopes.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<IFinoraDb>();
        var ctx = sp.GetRequiredService<RequestContext>();
        ctx.CorrelationId = "webhook-" + eventId[..Math.Min(eventId.Length, 24)];

        // Act on behalf of a workspace owner (integration identity); unknown workspace → 404 without detail.
        var owner = await db.Memberships.IgnoreQueryFilters()
            .Where(m => m.WorkspaceId == evt.WorkspaceId && m.Role == Domain.Workspaces.WorkspaceRole.Owner)
            .OrderBy(m => m.CreatedAt).Select(m => (Guid?)m.UserId).FirstOrDefaultAsync(ct);
        if (owner is null)
        {
            return Results.NotFound();
        }

        ctx.SetUser(owner.Value);
        ctx.SetWorkspace((await sp.GetRequiredService<WorkspaceService>().ResolveAsync(owner.Value, evt.WorkspaceId, ct))!);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var inserted = await db.Database.ExecuteSqlAsync(
            $"insert into webhook_events (provider, event_id, received_at, payload, status) values ({SandboxProvider}, {eventId}, {time.GetUtcNow()}, {body}::jsonb, 'RECEIVED') on conflict do nothing", ct);
        if (inserted == 0)
        {
            await tx.RollbackAsync(ct);
            return Results.Ok(new { status = "duplicate" });
        }

        var duplicate = await db.Transactions.AnyAsync(t => t.AccountId == evt.AccountId && t.ExternalId == evt.ExternalId && t.Status != TransactionStatus.Cancelled, ct);
        Guid? createdId = null;
        if (!duplicate)
        {
            var service = sp.GetRequiredService<TransactionService>();
            var runner = sp.GetRequiredService<CommandRunner>();
            var account = await service.LoadAccountRefAsync(evt.AccountId, "accountId", ct);
            var kind = amount > 0 ? CategoryKind.Income : CategoryKind.Expense;
            var name = kind == CategoryKind.Income ? DefaultCategories.OtherIncome : DefaultCategories.OtherExpense;
            var categoryId = await db.Categories.Where(c => c.Kind == kind && c.Name == name).Select(c => c.Id).FirstAsync(ct);
            var category = await service.LoadCategoryRefAsync(categoryId, ct);
            var op = runner.OperationContext();
            var (t, draft) = Transaction.CreateIncomeOrExpense(
                ctx.WorkspaceId, ctx.Currency, amount > 0 ? TransactionType.Income : TransactionType.Expense, true,
                evt.Description, null, new Domain.Monetary.Money(Math.Abs(amount), ctx.Currency), account, category, evt.Date, null, evt.Date, op, TransactionOrigin.Integration);
            t.SetImportOrigin(TransactionOrigin.Integration, null, evt.ExternalId, null);
            db.Transactions.Add(t);
            await service.PostSettlementAsync(t, draft, op, ct);
            createdId = t.Id;
            db.AuditEvents.Add(Domain.Audit.AuditEvent.Create(ctx.WorkspaceId, ctx.UserId, "webhookTransactionPosted", "Transaction", t.Id, null, ctx.CorrelationId, time.GetUtcNow()));
        }

        await db.SaveChangesAsync(ct);
        await db.Database.ExecuteSqlAsync($"update webhook_events set status = {(duplicate ? "DUPLICATE_EXTERNAL_ID" : "PROCESSED")}, transaction_id = {createdId} where provider = {SandboxProvider} and event_id = {eventId}", ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new { status = duplicate ? "duplicate_external_id" : "processed", transactionId = createdId });
    }

    private static IResult Unauthorized() =>
        Results.Problem(statusCode: 401, title: "Assinatura inválida.", extensions: new Dictionary<string, object?> { ["code"] = ErrorCodes.WebhookSignatureInvalid });

    public static string Sign(string secret, long unixSeconds, string body)
    {
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{unixSeconds.ToString(CultureInfo.InvariantCulture)}.{body}"));
        return $"t={unixSeconds.ToString(CultureInfo.InvariantCulture)},v1={Convert.ToHexString(mac).ToLowerInvariant()}";
    }

    public static bool Verify(string header, string body, string secret, DateTimeOffset now)
    {
        var parts = header.Split(',', StringSplitOptions.TrimEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
        if (!parts.TryGetValue("t", out var t) || !parts.TryGetValue("v1", out var v1) || !long.TryParse(t, CultureInfo.InvariantCulture, out var ts))
        {
            return false;
        }

        if (Math.Abs(now.ToUnixTimeSeconds() - ts) > 300)
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Sign(secret, ts, body).Split("v1=")[1]);
        var given = Encoding.ASCII.GetBytes(v1.ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }
}

/// <summary>Hosted worker: drains the job queue and schedules maintenance (BR-014-50, BR-009-21).</summary>
public sealed class JobWorker(JobProcessor processor, IServiceScopeFactory scopes, TimeProvider time, IConfiguration config, ILogger<JobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var poll = TimeSpan.FromMilliseconds(config.GetValue("Jobs:PollMilliseconds", 1000));
        var maintenanceEvery = TimeSpan.FromMinutes(config.GetValue("Jobs:MaintenanceMinutes", 60));
        var nextMaintenance = time.GetUtcNow();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (time.GetUtcNow() >= nextMaintenance)
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<IFinoraDb>();
                    var pending = await db.BackgroundJobs.AnyAsync(j => j.Kind == MaintenanceJobHandler.JobKind && (j.Status == JobStatus.Pending || j.Status == JobStatus.Running), stoppingToken);
                    if (!pending)
                    {
                        scope.ServiceProvider.GetRequiredService<JobQueue>().Enqueue(MaintenanceJobHandler.JobKind, new { });
                        await db.SaveChangesAsync(stoppingToken);
                    }

                    nextMaintenance = time.GetUtcNow() + maintenanceEvery;
                }

                if (await processor.DrainAsync(stoppingToken) == 0)
                {
                    await Task.Delay(poll, time, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Job worker loop error");
                await Task.Delay(TimeSpan.FromSeconds(5), time, stoppingToken);
            }
        }
    }
}
