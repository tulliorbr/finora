using System.Diagnostics;
using System.Text.Json;
using Finora.Application.Common;
using Finora.Application.Workspaces;
using Finora.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Finora.Application.Jobs;

/// <summary>
/// Runs queued jobs one at a time per worker (BR-014-50): claim → scope with the job's identity → handler → complete,
/// or retry with exponential backoff (max 3 attempts). Domain errors are permanent (no retry).
/// </summary>
public sealed class JobProcessor(IServiceScopeFactory scopes, TimeProvider time, ILogger<JobProcessor> logger)
{
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    /// <summary>Processes jobs until none is due. Returns how many ran (used by tests and the hosted worker).</summary>
    public async Task<int> DrainAsync(CancellationToken ct)
    {
        var count = 0;
        while (!ct.IsCancellationRequested && await RunOnceAsync(ct))
        {
            count++;
        }

        return count;
    }

    public async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        BackgroundJob? job;
        await using (var claimScope = scopes.CreateAsyncScope())
        {
            job = await claimScope.ServiceProvider.GetRequiredService<IJobStore>().ClaimNextAsync(time.GetUtcNow(), Lease, ct);
        }

        if (job is null)
        {
            return false;
        }

        // One span per job, a new trace root (the enqueuing request has long finished). NFR-OBS-02.
        using var activity = FinoraMetrics.Jobs.StartActivity($"job {job.Kind}", ActivityKind.Consumer, parentContext: default);
        activity?.SetTag("finora.job.kind", job.Kind);
        activity?.SetTag("finora.job.id", job.Id.ToString());
        activity?.SetTag("finora.job.attempt", job.Attempts);
        var sw = Stopwatch.StartNew();
        using var payloadDoc = JsonDocument.Parse(job.Payload);
        var payload = payloadDoc.RootElement;
        try
        {
            await using (var scope = scopes.CreateAsyncScope())
            {
                var handler = await PrepareAsync(scope.ServiceProvider, job, ct);
                await handler.HandleAsync(payload, ct);
            }

            await using (var done = scopes.CreateAsyncScope())
            {
                await done.ServiceProvider.GetRequiredService<IJobStore>().CompleteAsync(job.Id, time.GetUtcNow(), ct);
            }

            FinoraMetrics.JobDuration.Record(sw.Elapsed.TotalMilliseconds, new KeyValuePair<string, object?>("kind", job.Kind), new KeyValuePair<string, object?>("outcome", "succeeded"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            var permanent = ex is DomainException or WorkspaceRequiredException or NotAuthenticatedException || job.Attempts >= BackgroundJob.MaxAttempts;
            var error = ex is DomainException d ? $"{d.Code}: {d.Message}" : $"{ex.GetType().Name}: {ex.Message}{(ex.InnerException is { } inner ? " -> " + inner.Message : string.Empty)}";
            activity?.SetStatus(ActivityStatusCode.Error, ex.GetType().Name);
            logger.LogWarning(ex, "Job {JobId} ({Kind}) attempt {Attempt} failed; permanent={Permanent}", job.Id, job.Kind, job.Attempts, permanent);
            DateTimeOffset? retryAt = permanent ? null : time.GetUtcNow() + TimeSpan.FromSeconds(5 * Math.Pow(2, job.Attempts));
            await using (var fail = scopes.CreateAsyncScope())
            {
                await fail.ServiceProvider.GetRequiredService<IJobStore>().RetryOrFailAsync(job.Id, error, retryAt, time.GetUtcNow(), ct);
            }

            if (permanent)
            {
                await using var failScope = scopes.CreateAsyncScope();
                try
                {
                    var handler = await PrepareAsync(failScope.ServiceProvider, job, ct);
                    await handler.OnFailedAsync(payload, error, ct);
                }
                catch (Exception onFailed)
                {
                    logger.LogError(onFailed, "OnFailed handler of job {JobId} failed", job.Id);
                }
            }

            FinoraMetrics.JobDuration.Record(sw.Elapsed.TotalMilliseconds, new KeyValuePair<string, object?>("kind", job.Kind), new KeyValuePair<string, object?>("outcome", permanent ? "failed" : "retry"));
        }

        return true;
    }

    private static async Task<IJobHandler> PrepareAsync(IServiceProvider sp, BackgroundJob job, CancellationToken ct)
    {
        var ctx = sp.GetRequiredService<RequestContext>();
        ctx.CorrelationId = Activity.Current?.TraceId.ToString() ?? "job-" + job.Id.ToString("N")[..12];
        if (job.UserId is { } user)
        {
            ctx.SetUser(user);
            if (job.WorkspaceId is { } ws)
            {
                // Membership is re-checked: a removed member's pending job fails (NOT_FOUND).
                ctx.SetWorkspace(await sp.GetRequiredService<WorkspaceService>().ResolveAsync(user, ws, ct) ?? throw new NotFoundException("Workspace"));
            }
        }

        return sp.GetServices<IJobHandler>().SingleOrDefault(h => h.Kind == job.Kind)
            ?? throw new InvalidOperationException($"No handler for job kind '{job.Kind}'.");
    }
}
