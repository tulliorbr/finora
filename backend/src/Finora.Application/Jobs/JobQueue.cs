using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Common;

namespace Finora.Application.Jobs;

/// <summary>Handles one job kind. Runs inside a DI scope whose <see cref="RequestContext"/> is the job's user/workspace.</summary>
public interface IJobHandler
{
    string Kind { get; }

    Task HandleAsync(JsonElement payload, CancellationToken ct);

    /// <summary>Called (in a fresh scope) when the job fails permanently.</summary>
    Task OnFailedAsync(JsonElement payload, string error, CancellationToken ct);
}

/// <summary>Enqueues jobs in the caller's unit of work (BR-014-50): the job exists iff the command commits.</summary>
public sealed class JobQueue(IFinoraDb db, RequestContext ctx, WorkspaceClock clock)
{
    public BackgroundJob Enqueue(string kind, object payload, TimeSpan? delay = null)
    {
        var job = new BackgroundJob
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = ctx.HasWorkspace ? ctx.WorkspaceId : null,
            UserId = ctx.IsAuthenticated ? ctx.UserId : null,
            Kind = kind,
            Payload = JsonSerializer.Serialize(payload),
            Status = JobStatus.Pending,
            RunAfter = clock.Now + (delay ?? TimeSpan.Zero),
            CreatedAt = clock.Now,
        };
        db.BackgroundJobs.Add(job);
        return job;
    }
}

/// <summary>Claims jobs with FOR UPDATE SKIP LOCKED (implemented in Infrastructure).</summary>
public interface IJobStore
{
    Task<BackgroundJob?> ClaimNextAsync(DateTimeOffset now, TimeSpan lease, CancellationToken ct);

    Task CompleteAsync(Guid jobId, DateTimeOffset now, CancellationToken ct);

    Task RetryOrFailAsync(Guid jobId, string error, DateTimeOffset? retryAt, DateTimeOffset now, CancellationToken ct);
}
