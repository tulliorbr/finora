using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Application.Ledger;
using Finora.Application.Recurrence;
using Finora.Domain.Accounts;
using Finora.Domain.Common;
using Finora.Domain.Monetary;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;
using Finora.Domain.Workspaces;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Transactions;

public sealed record CreateTransactionInput(
    Guid IdempotencyKey,
    TransactionType Type,
    TransactionStatus Status,
    string Description,
    string? Notes,
    decimal Amount,
    Guid AccountId,
    Guid CategoryId,
    DateOnly? CompetenceDate,
    DateOnly? DueDate,
    DateOnly? SettlementDate);

public sealed record CreateTransferInput(
    Guid IdempotencyKey,
    TransactionStatus Status,
    Guid FromAccountId,
    Guid ToAccountId,
    decimal Amount,
    string? Description,
    string? Notes,
    DateOnly? CompetenceDate,
    DateOnly? DueDate,
    DateOnly? SettlementDate);

public sealed record SettleTransactionInput(Guid IdempotencyKey, Guid TransactionId, int ExpectedVersion, DateOnly? SettlementDate, decimal? Amount, Guid? AccountId);

public sealed record CancelTransactionInput(Guid IdempotencyKey, Guid TransactionId, int ExpectedVersion, string? Reason);

public sealed record UpdateTransactionInput(
    Guid TransactionId,
    int ExpectedVersion,
    SeriesEditScope Scope,
    string? Description,
    string? Notes,
    decimal? Amount,
    Guid? AccountId,
    Guid? CategoryId,
    DateOnly? CompetenceDate,
    DateOnly? DueDate);

public sealed record ReverseTransactionInput(Guid IdempotencyKey, Guid TransactionId, int ExpectedVersion, decimal? Amount, DateOnly? ReversalDate, string Reason);

public sealed record AdjustTransactionInput(
    Guid IdempotencyKey,
    Guid TransactionId,
    int ExpectedVersion,
    decimal? Amount,
    Guid? AccountId,
    Guid? DestinationAccountId,
    DateOnly? SettlementDate,
    DateOnly? CompetenceDate,
    string Reason);

public sealed record ReclassifyTransactionInput(Guid IdempotencyKey, Guid TransactionId, int ExpectedVersion, Guid CategoryId, string? Reason);

/// <summary>Transaction use cases (SPEC-009, SPEC-010).</summary>
public sealed class TransactionService(
    IFinoraDb db,
    ILedgerStore store,
    RequestContext ctx,
    CommandRunner runner,
    LedgerPoster poster,
    RecurrenceService recurrence)
{
    public async Task<CommandResult> CreateAsync(CreateTransactionInput input, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("createTransaction", input.IdempotencyKey, input, async (op, c) =>
        {
            var settled = IsSettledCreate(input.Status);
            if (!settled)
            {
                // INV-09: planned transactions hold a shared lock so a concurrent archive cannot slip in.
                await store.LockEntitiesAsync(ctx.WorkspaceId, [input.AccountId], [input.CategoryId], exclusive: false, c);
            }

            var account = await LoadAccountRefAsync(input.AccountId, "accountId", c);
            var category = await LoadCategoryRefAsync(input.CategoryId, c);
            var (tx, draft) = Transaction.CreateIncomeOrExpense(
                ctx.WorkspaceId, ctx.Currency, input.Type, settled, input.Description, input.Notes, Money(input.Amount),
                account, category, input.CompetenceDate, input.DueDate, input.SettlementDate, op);
            db.Transactions.Add(tx);
            await PostSettlementAsync(tx, draft, op, c);
            return (tx.Id, Audit(tx, new { tx.Type, tx.Status }));
        }, ct);
    }

    public async Task<CommandResult> CreateTransferAsync(CreateTransferInput input, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("createTransfer", input.IdempotencyKey, input, async (op, c) =>
        {
            var settled = IsSettledCreate(input.Status);
            if (!settled)
            {
                await store.LockEntitiesAsync(ctx.WorkspaceId, [input.FromAccountId, input.ToAccountId], [], exclusive: false, c);
            }

            var from = await LoadAccountRefAsync(input.FromAccountId, "fromAccountId", c);
            var to = await LoadAccountRefAsync(input.ToAccountId, "toAccountId", c);
            var (tx, draft) = Transaction.CreateTransfer(
                ctx.WorkspaceId, ctx.Currency, settled, input.Description, input.Notes, Money(input.Amount), from, to,
                input.CompetenceDate, input.DueDate, input.SettlementDate, op);
            db.Transactions.Add(tx);
            await PostSettlementAsync(tx, draft, op, c);
            return (tx.Id, Audit(tx, new { tx.Type, tx.Status }));
        }, ct);
    }

    public async Task<CommandResult> SettleAsync(SettleTransactionInput input, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("settleTransaction", input.IdempotencyKey, input, async (op, c) =>
        {
            var tx = await LoadForUpdateAsync(input.TransactionId, input.ExpectedVersion, c);
            var account = await LoadAccountRefAsync(input.AccountId ?? tx.AccountId, "accountId", c);
            var category = tx.CategoryId is { } cid ? await LoadCategoryRefAsync(cid, c) : null;
            var destination = tx.DestinationAccountId is { } did ? await LoadAccountRefAsync(did, "destinationAccountId", c) : null;
            var draft = tx.Settle(input.SettlementDate, input.Amount is { } a ? Money(a) : null, account, category, destination, op);
            var entry = await poster.PostAsync(draft, op, c);
            tx.MarkSettlementEntry(entry.Id);
            return (tx.Id, Audit(tx, new { tx.Status, tx.SettlementDate }));
        }, ct);
    }

    public async Task<CommandResult> CancelAsync(CancelTransactionInput input, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("cancelTransaction", input.IdempotencyKey, input, async (op, c) =>
        {
            var tx = await LoadForUpdateAsync(input.TransactionId, input.ExpectedVersion, c);
            tx.Cancel(input.Reason, op);
            return (tx.Id, Audit(tx, new { tx.Status }));
        }, ct);
    }

    public async Task<CommandResult> UpdateAsync(UpdateTransactionInput input, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("updateTransaction", null, input, async (op, c) =>
        {
            var tx = await LoadForUpdateAsync(input.TransactionId, input.ExpectedVersion, c);
            if (tx.SeriesId is not null && tx.Status == TransactionStatus.Planned && input.Scope != SeriesEditScope.This)
            {
                await recurrence.ApplySeriesEditAsync(tx, input, op, c);
                return (tx.Id, Audit(tx, new { input.Scope }));
            }

            await ApplyUpdateAsync(tx, input, op, tx.SeriesId is not null, c);
            return (tx.Id, Audit(tx, new { input.Description, input.Notes, amountChanged = input.Amount is not null, input.AccountId, input.CategoryId, input.CompetenceDate, input.DueDate }));
        }, ct);
    }

    internal async Task ApplyUpdateAsync(Transaction tx, UpdateTransactionInput input, OperationContext op, bool markAsException, CancellationToken c)
    {
        if (tx.Status == TransactionStatus.Planned && (input.AccountId is not null || input.CategoryId is not null))
        {
            await store.LockEntitiesAsync(ctx.WorkspaceId, input.AccountId is { } a ? [a] : [], input.CategoryId is { } k ? [k] : [], exclusive: false, c);
        }

        var account = input.AccountId is { } aid ? await LoadAccountRefAsync(aid, "accountId", c) : null;
        var category = input.CategoryId is { } cid ? await LoadCategoryRefAsync(cid, c) : null;
        tx.Update(input.Description, input.Notes, input.Amount is { } amt ? Money(amt) : null, account, category, input.CompetenceDate, input.DueDate, op, markAsException);
    }

    public async Task<CommandResult> ReverseAsync(ReverseTransactionInput input, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("reverseTransaction", input.IdempotencyKey, input, async (op, c) =>
        {
            var tx = await LoadForUpdateAsync(input.TransactionId, input.ExpectedVersion, c);
            var draft = tx.Reverse(input.Amount is { } a ? Money(a) : null, input.ReversalDate, input.Reason, op);
            await poster.PostAsync(draft, op, c);
            return (tx.Id, Audit(tx, new { tx.Status, reversalDate = draft.EffectiveDate, input.Reason }));
        }, ct);
    }

    public async Task<CommandResult> AdjustAsync(AdjustTransactionInput input, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("adjustTransaction", input.IdempotencyKey, input, async (op, c) =>
        {
            var tx = await LoadForUpdateAsync(input.TransactionId, input.ExpectedVersion, c);
            var before = new { tx.AccountId, tx.DestinationAccountId, tx.SettlementDate, tx.CompetenceDate };
            var account = input.AccountId is { } aid ? await LoadAccountRefAsync(aid, "accountId", c) : null;
            var destination = input.DestinationAccountId is { } did ? await LoadAccountRefAsync(did, "destinationAccountId", c) : null;
            var drafts = tx.Adjust(input.Amount is { } a ? Money(a) : null, account, destination, input.SettlementDate, input.CompetenceDate, input.Reason, op);
            await poster.PostAsync(drafts, op, c);
            var after = new { tx.AccountId, tx.DestinationAccountId, tx.SettlementDate, tx.CompetenceDate };
            return (tx.Id, Audit(tx, new { before, after, amountChanged = input.Amount is not null, input.Reason }));
        }, ct);
    }

    public async Task<CommandResult> ReclassifyAsync(ReclassifyTransactionInput input, CancellationToken ct)
    {
        ctx.Require(Permission.WriteTransactions);
        return await runner.RunAsync("reclassifyTransaction", input.IdempotencyKey, input, async (op, c) =>
        {
            var tx = await LoadForUpdateAsync(input.TransactionId, input.ExpectedVersion, c);
            var before = tx.CategoryId;
            var category = await LoadCategoryRefAsync(input.CategoryId, c);
            var draft = tx.Reclassify(category, input.Reason, op);
            await poster.PostAsync(draft, op, c);
            return (tx.Id, Audit(tx, new { from = before, to = tx.CategoryId }));
        }, ct);
    }

    // ------------------------------------------------------------------ helpers shared with recurrence/import

    public async Task<AccountRef> LoadAccountRefAsync(Guid id, string field, CancellationToken ct) =>
        await db.FinancialAccounts.Where(a => a.Id == id)
            .Select(a => new AccountRef(a.Id, a.LedgerAccountId, a.Status == ResourceStatus.Active, a.Currency))
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Conta", field);

    public async Task<CategoryRef> LoadCategoryRefAsync(Guid id, CancellationToken ct) =>
        await db.Categories.Where(x => x.Id == id)
            .Select(x => new CategoryRef(x.Id, x.LedgerAccountId, x.Kind, x.Status == ResourceStatus.Active))
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Categoria", "categoryId");

    public async Task PostSettlementAsync(Transaction tx, Domain.Ledger.JournalEntryDraft? draft, OperationContext op, CancellationToken ct)
    {
        if (draft is null)
        {
            return;
        }

        var entry = await poster.PostAsync(draft, op, ct);
        tx.MarkSettlementEntry(entry.Id);
    }

    private async Task<Transaction> LoadForUpdateAsync(Guid id, int expectedVersion, CancellationToken ct)
    {
        await store.LockTransactionAsync(ctx.WorkspaceId, id, ct);
        var tx = await db.Transactions.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Movimentação", "transactionId");
        tx.EnsureVersion(expectedVersion);
        return tx;
    }

    private Money Money(decimal amount) => new(amount, ctx.Currency);

    private static bool IsSettledCreate(TransactionStatus status) => status switch
    {
        TransactionStatus.Settled => true,
        TransactionStatus.Planned => false,
        _ => throw new ValidationException(ErrorCodes.InvalidValue, "Status inicial deve ser PLANNED ou SETTLED.", "status"),
    };

    private static AuditEntry Audit(Transaction tx, object changes) => new(nameof(Transaction), tx.Id, changes);
}
