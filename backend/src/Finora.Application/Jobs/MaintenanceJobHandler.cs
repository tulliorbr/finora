using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Application.Imports;
using Finora.Application.Ledger;
using Finora.Application.Recurrence;
using Finora.Application.Workspaces;
using Finora.Domain.Workspaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Finora.Application.Jobs;

/// <summary>
/// Periodic maintenance (scheduled by the API worker): recurrence materialization per workspace (BR-009-21),
/// import expiration (BR-014-43) and ledger reconciliation metric (BR-011-35).
/// </summary>
public sealed class MaintenanceJobHandler(IServiceScopeFactory scopes, IFinoraDb db, ImportService imports, Reconciler reconciler, ILogger<MaintenanceJobHandler> logger) : IJobHandler
{
    public const string JobKind = "maintenance.run";

    public string Kind => JobKind;

    public async Task HandleAsync(JsonElement payload, CancellationToken ct)
    {
        var owners = await db.Memberships.IgnoreQueryFilters()
            .Where(m => m.Role == WorkspaceRole.Owner)
            .OrderBy(m => m.CreatedAt)
            .Select(m => new { m.WorkspaceId, m.UserId })
            .ToListAsync(ct);
        var workspaces = owners.GroupBy(m => m.WorkspaceId).Select(g => new { WorkspaceId = g.Key, Owner = g.First().UserId }).ToList();
        var materialized = 0;
        foreach (var w in workspaces)
        {
            await using var scope = scopes.CreateAsyncScope();
            var ctx = scope.ServiceProvider.GetRequiredService<RequestContext>();
            ctx.SetUser(w.Owner);
            ctx.CorrelationId = "maintenance";
            var info = await scope.ServiceProvider.GetRequiredService<WorkspaceService>().ResolveAsync(w.Owner, w.WorkspaceId, ct);
            if (info is null)
            {
                continue;
            }

            ctx.SetWorkspace(info);
            try
            {
                materialized += await scope.ServiceProvider.GetRequiredService<RecurrenceService>().MaterializeWorkspaceAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Recurrence materialization failed for workspace {WorkspaceId}", w.WorkspaceId);
            }
        }

        var expired = await imports.ExpireAsync(ct);
        var divergences = await reconciler.CheckAsync(null, ct);
        FinoraMetrics.SetDivergences(divergences.Count);
        if (divergences.Count > 0)
        {
            logger.LogCritical("Ledger reconciliation found {Count} divergences", divergences.Count);
        }

        logger.LogInformation("Maintenance: {Materialized} occurrences materialized, {Expired} imports expired", materialized, expired);
    }

    public Task OnFailedAsync(JsonElement payload, string error, CancellationToken ct) => Task.CompletedTask;
}
