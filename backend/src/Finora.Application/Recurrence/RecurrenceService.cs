using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Application.Transactions;
using Finora.Domain.Accounts;
using Finora.Domain.Common;
using Finora.Domain.Monetary;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;
using Finora.Domain.Workspaces;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Recurrence;

public sealed record CreateRecurringSeriesInput(
    Guid IdempotencyKey,
    TransactionType Type,
    string Description,
    string? Notes,
    decimal Amount,
    Guid AccountId,
    Guid CategoryId,
    RecurrenceFrequency Frequency,
    int Interval,
    DateOnly StartDate,
    RecurrenceEndType EndType,
    DateOnly? UntilDate,
    int? OccurrenceCount);

/// <summary>Recurring series and materialization (SPEC-009 §6.1).</summary>
public sealed class RecurrenceService(IFinoraDb db, ILedgerStore store, RequestContext ctx, CommandRunner runner)
{
    public const string SplitReason = "SERIES_SPLIT";
    public const string EndedReason = "SERIES_ENDED";

    public async Task<CommandResult> CreateAsync(CreateRecurringSeriesInput input, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("createRecurringSeries", input.IdempotencyKey, input, async (op, c) =>
        {
            await store.LockEntitiesAsync(ctx.WorkspaceId, [input.AccountId], [input.CategoryId], exclusive: false, c);
            var (account, category) = await RefsAsync(input.AccountId, input.CategoryId, c);
            var rule = new RecurrenceRule(input.Frequency, input.Interval, input.StartDate, input.EndType, input.UntilDate, input.OccurrenceCount);
            var series = RecurringSeries.Create(ctx.WorkspaceId, ctx.Currency, input.Type, input.Description, input.Notes, new Money(input.Amount, ctx.Currency), account, category, rule, op);
            db.RecurringSeries.Add(series);
            Materialize(series, account, category, op);
            return (series.Id, new AuditEntry(nameof(RecurringSeries), series.Id, new { input.Frequency, input.Interval, input.StartDate, input.EndType }));
        }, ct);
    }

    public async Task<CommandResult> EndAsync(Guid seriesId, int expectedVersion, DateOnly lastDate, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("endRecurringSeries", null, new { seriesId, expectedVersion, lastDate }, async (op, c) =>
        {
            var series = await db.RecurringSeries.SingleOrDefaultAsync(s => s.Id == seriesId, c) ?? throw new NotFoundException("Recorrência", "seriesId");
            series.EnsureVersion(expectedVersion);
            series.End(lastDate);
            var pending = await db.Transactions
                .Where(t => t.SeriesId == seriesId && t.Status == TransactionStatus.Planned && t.DueDate > lastDate)
                .ToListAsync(c);
            foreach (var t in pending)
            {
                t.CancelBySeries(EndedReason, op);
            }

            return (series.Id, new AuditEntry(nameof(RecurringSeries), series.Id, new { lastDate, cancelled = pending.Count }));
        }, ct);
    }

    /// <summary>BR-009-24: THIS_AND_FUTURE and ALL scopes. Called inside the update command transaction.</summary>
    internal async Task ApplySeriesEditAsync(Transaction occurrence, UpdateTransactionInput input, OperationContext op, CancellationToken ct)
    {
        var series = await db.RecurringSeries.SingleAsync(s => s.Id == occurrence.SeriesId, ct);
        if (series.Status != SeriesStatus.Active)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidStateTransition, "A recorrência já foi encerrada; edite somente esta ocorrência.");
        }

        if (input.AccountId is not null || input.CategoryId is not null)
        {
            await store.LockEntitiesAsync(ctx.WorkspaceId, input.AccountId is { } a ? [a] : [], input.CategoryId is { } k ? [k] : [], exclusive: false, ct);
        }

        var amount = input.Amount is { } amt ? new Money(amt, ctx.Currency) : (Money?)null;
        if (input.Scope == SeriesEditScope.All)
        {
            series.UpdateTemplate(input.Description, input.Notes, amount, input.AccountId, input.CategoryId);
            var (account, category) = await RefsAsync(series.AccountId, series.CategoryId, ct);
            var targets = await db.Transactions
                .Where(t => t.SeriesId == series.Id && t.Status == TransactionStatus.Planned && !t.IsSeriesException)
                .ToListAsync(ct);
            foreach (var t in targets)
            {
                t.Update(input.Description, input.Notes, amount, input.AccountId is null ? null : account, input.CategoryId is null ? null : category, null, null, op);
            }

            return;
        }

        // THIS_AND_FUTURE: end the original before this occurrence and start a new series from it.
        var splitDate = occurrence.DueDate!.Value;
        var futures = await db.Transactions
            .Where(t => t.SeriesId == series.Id && t.Status == TransactionStatus.Planned && !t.IsSeriesException && t.DueDate >= splitDate)
            .ToListAsync(ct);
        foreach (var t in futures)
        {
            t.CancelBySeries(SplitReason, op);
        }

        var original = series.Rule;
        int? remainingCount = original.EndType == RecurrenceEndType.Count ? Math.Max(1, original.OccurrenceCount!.Value - occurrence.OccurrenceIndex!.Value) : null;
        var startDate = input.DueDate ?? splitDate;
        var rule = new RecurrenceRule(original.Frequency, original.Interval, startDate, original.EndType, original.UntilDate is { } u && u < startDate ? startDate : original.UntilDate, remainingCount);
        series.EndBefore(splitDate);

        var (newAccount, newCategory) = await RefsAsync(input.AccountId ?? series.AccountId, input.CategoryId ?? series.CategoryId, ct);
        var next = RecurringSeries.Create(
            ctx.WorkspaceId,
            ctx.Currency,
            series.Type,
            input.Description ?? series.Description,
            input.Notes ?? series.Notes,
            amount ?? new Money(series.Amount, ctx.Currency),
            newAccount,
            newCategory,
            rule,
            op,
            splitFrom: series.Id);
        db.RecurringSeries.Add(next);

        // Occurrences of the original at/after the split that were NOT regenerated (settled, cancelled by the user,
        // exceptions) keep covering their period: the new series must not create a second obligation for them.
        var splitIndex = occurrence.OccurrenceIndex!.Value;
        var regeneratedIds = futures.Select(t => t.Id).ToHashSet();
        var preserved = await db.Transactions
            .Where(t => t.SeriesId == series.Id && t.OccurrenceIndex >= splitIndex && t.Id != occurrence.Id)
            .Select(t => new { t.Id, Index = t.OccurrenceIndex!.Value })
            .ToListAsync(ct);
        var skip = preserved.Where(p => !regeneratedIds.Contains(p.Id)).Select(p => p.Index - splitIndex).ToHashSet();
        Materialize(next, newAccount, newCategory, op, skip);
    }

    /// <summary>Job entry point: materializes all active series of the current workspace (BR-009-21/22).</summary>
    public async Task<int> MaterializeWorkspaceAsync(CancellationToken ct)
    {
        var created = 0;
        await runner.RunAsync("materializeRecurrences", null, new { }, async (op, c) =>
        {
            var seriesList = await db.RecurringSeries.Where(s => s.Status == SeriesStatus.Active).ToListAsync(c);
            foreach (var s in seriesList)
            {
                var (account, category) = await RefsAsync(s.AccountId, s.CategoryId, c);
                if (!account.IsActive || !category.IsActive)
                {
                    continue;
                }

                created += Materialize(s, account, category, op);
            }

            return (ctx.WorkspaceId, new AuditEntry("RecurringSeries", ctx.WorkspaceId, new { created }));
        }, ct);
        return created;
    }

    private int Materialize(RecurringSeries series, AccountRef account, Domain.Transactions.CategoryRef category, OperationContext op, IReadOnlySet<int>? skip = null)
    {
        var count = 0;
        foreach (var (index, date) in series.PendingOccurrences(op.Today))
        {
            if (skip?.Contains(index) == true)
            {
                series.MarkMaterialized(index);
                continue;
            }

            db.Transactions.Add(Transaction.CreateOccurrence(
                ctx.WorkspaceId, ctx.Currency, series.Type, series.Description, series.Notes, new Money(series.Amount, ctx.Currency),
                account, category, series.Id, index, date, op));
            series.MarkMaterialized(index);
            count++;
        }

        return count;
    }

    private async Task<(AccountRef Account, Domain.Transactions.CategoryRef Category)> RefsAsync(Guid accountId, Guid categoryId, CancellationToken ct)
    {
        var account = await db.FinancialAccounts.Where(a => a.Id == accountId)
            .Select(a => new AccountRef(a.Id, a.LedgerAccountId, a.Status == ResourceStatus.Active, a.Currency))
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Conta", "accountId");
        var category = await db.Categories.Where(x => x.Id == categoryId)
            .Select(x => new Domain.Transactions.CategoryRef(x.Id, x.LedgerAccountId, x.Kind, x.Status == ResourceStatus.Active))
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Categoria", "categoryId");
        return (account, category);
    }
}
