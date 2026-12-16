using Finora.Application.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Finora.Infrastructure.Persistence;

/// <summary>Postgres-backed job queue with FOR UPDATE SKIP LOCKED (ADR-0009, BR-014-50). Safe with N workers.</summary>
internal sealed class JobStore(FinoraDbContext db) : IJobStore
{
    public async Task<BackgroundJob?> ClaimNextAsync(DateTimeOffset now, TimeSpan lease, CancellationToken ct)
    {
        var until = now + lease;
        var claimed = await db.BackgroundJobs.FromSql($"""
            update background_jobs set status = 'Running', attempts = attempts + 1, locked_until = {until}
            where id = (
              select id from background_jobs
              where (status = 'Pending' and run_after <= {now}) or (status = 'Running' and locked_until < {now})
              order by run_after
              limit 1
              for update skip locked)
            returning *
            """).AsNoTracking().ToListAsync(ct);
        return claimed.FirstOrDefault();
    }

    public Task CompleteAsync(Guid jobId, DateTimeOffset now, CancellationToken ct) =>
        db.BackgroundJobs.Where(j => j.Id == jobId).ExecuteUpdateAsync(s => s
            .SetProperty(j => j.Status, JobStatus.Succeeded)
            .SetProperty(j => j.CompletedAt, now)
            .SetProperty(j => j.LockedUntil, (DateTimeOffset?)null), ct);

    public Task RetryOrFailAsync(Guid jobId, string error, DateTimeOffset? retryAt, DateTimeOffset now, CancellationToken ct) =>
        db.BackgroundJobs.Where(j => j.Id == jobId).ExecuteUpdateAsync(s => s
            .SetProperty(j => j.Status, retryAt == null ? JobStatus.Failed : JobStatus.Pending)
            .SetProperty(j => j.RunAfter, j => retryAt ?? j.RunAfter)
            .SetProperty(j => j.LastError, error.Length > 2000 ? error.Substring(0, 2000) : error)
            .SetProperty(j => j.CompletedAt, retryAt == null ? now : null)
            .SetProperty(j => j.LockedUntil, (DateTimeOffset?)null), ct);
}
