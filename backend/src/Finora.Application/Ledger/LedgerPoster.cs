using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Ledger;

/// <summary>
/// The only component that writes journal entries (BR-010-41). Validates INV-01 (domain + DB trigger),
/// INV-03 and INV-08 under row locks taken in ascending order, and applies balance deltas atomically (BR-011-34).
/// Must run inside the CommandRunner transaction.
/// </summary>
public sealed class LedgerPoster(IFinoraDb db, ILedgerStore store, RequestContext ctx)
{
    public async Task<IReadOnlyList<JournalEntry>> PostAsync(IReadOnlyList<JournalEntryDraft> drafts, OperationContext op, CancellationToken ct)
    {
        if (drafts.Count == 0)
        {
            return [];
        }

        var workspaceId = ctx.WorkspaceId;
        var entries = drafts.Select(d => JournalEntry.FromDraft(workspaceId, ctx.Workspace.Currency, d, op.UserId, op.Now, ctx.CorrelationId)).ToList();
        var ledgerIds = entries.SelectMany(e => e.Postings).Select(p => p.LedgerAccountId).Distinct().ToList();

        var targets = await store.LockTargetsAsync(workspaceId, ledgerIds, ct);
        if (targets.Count != ledgerIds.Count)
        {
            // INV-03: a posting would reference a ledger account of another workspace (or a missing one).
            throw new InvalidOperationException($"{ErrorCodes.LedgerInvariantViolation}: ledger account outside workspace.");
        }

        foreach (var t in targets.Where(t => !t.IsActive))
        {
            throw t.Kind == LedgerTargetKind.FinancialAccount
                ? new BusinessRuleException(ErrorCodes.AccountArchived, "A conta está arquivada; reative-a para registrar lançamentos.", "accountId")
                : new BusinessRuleException(ErrorCodes.CategoryArchived, "A categoria está arquivada; reative-a para registrar lançamentos.", "categoryId");
        }

        var deltas = entries.SelectMany(e => e.Postings)
            .GroupBy(p => p.LedgerAccountId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        await store.ApplyBalanceDeltasAsync(workspaceId, deltas, ct);

        db.JournalEntries.AddRange(entries);
        foreach (var e in entries)
        {
            FinoraMetrics.EntriesPosted.Add(1, new KeyValuePair<string, object?>("type", e.Type.ToString()));
        }

        return entries;
    }

    public async Task<JournalEntry> PostAsync(JournalEntryDraft draft, OperationContext op, CancellationToken ct) =>
        (await PostAsync([draft], op, ct))[0];
}

public sealed record ReconciliationDivergence(Guid WorkspaceId, Guid LedgerAccountId, decimal Stored, decimal FromPostings);

/// <summary>INV-05 / INV-12 verification (BR-011-35). Never auto-corrects.</summary>
public sealed class Reconciler(IFinoraDb db)
{
    public async Task<IReadOnlyList<ReconciliationDivergence>> CheckAsync(Guid? workspaceId, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<ReconciliationDivergence>($"""
            select b.workspace_id, b.ledger_account_id, b.balance as stored,
                   coalesce(p.total, 0) as from_postings
            from account_balances b
            left join (select ledger_account_id, sum(amount) as total from postings group by ledger_account_id) p
              on p.ledger_account_id = b.ledger_account_id
            where ({workspaceId}::uuid is null or b.workspace_id = {workspaceId}::uuid)
              and b.balance <> coalesce(p.total, 0)
            union all
            select w.id, '00000000-0000-0000-0000-000000000000'::uuid, 0::numeric, s.total
            from workspaces w
            join (select workspace_id, sum(amount) as total from postings group by workspace_id) s on s.workspace_id = w.id
            where ({workspaceId}::uuid is null or w.id = {workspaceId}::uuid) and s.total <> 0
            """).ToListAsync(ct);
        if (workspaceId is null)
        {
            FinoraMetrics.SetDivergences(rows.Count);
        }

        return rows;
    }
}
