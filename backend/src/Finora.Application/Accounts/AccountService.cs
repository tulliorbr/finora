using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Application.Ledger;
using Finora.Domain.Accounts;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Monetary;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;
using Finora.Domain.Workspaces;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Accounts;

public sealed record CreateAccountInput(Guid IdempotencyKey, string Name, AccountType Type, decimal InitialBalance, DateOnly? OpeningDate, string? Color, string? Icon);

public sealed record UpdateAccountInput(Guid IdempotencyKey, Guid AccountId, int ExpectedVersion, string? Name, AccountType? Type, decimal? InitialBalance, DateOnly? OpeningDate, string? Color, string? Icon);

/// <summary>Account use cases (SPEC-007).</summary>
public sealed class AccountService(IFinoraDb db, ILedgerStore store, RequestContext ctx, CommandRunner runner, LedgerPoster poster)
{
    public async Task<CommandResult> CreateAsync(CreateAccountInput input, CancellationToken ct)
    {
        ctx.Require(Permission.ManageAccounts);
        return await runner.RunAsync("createAccount", input.IdempotencyKey, input, async (op, c) =>
        {
            var active = await db.FinancialAccounts.CountAsync(a => a.Status == ResourceStatus.Active, c);
            if (active >= FinancialAccount.MaxActivePerWorkspace)
            {
                throw new BusinessRuleException(ErrorCodes.LimitExceeded, $"Limite de {FinancialAccount.MaxActivePerWorkspace} contas ativas atingido.");
            }

            var currency = ctx.Currency;
            var equityId = await OpeningBalancesLedgerIdAsync(c);
            var (account, ledger, opening) = FinancialAccount.Create(
                ctx.WorkspaceId, input.Name, input.Type, currency, new Money(input.InitialBalance, currency), input.OpeningDate, input.Color, input.Icon, equityId, op.Today, op.Now);
            await EnsureNameAvailableAsync(account.NameKey, null, c);
            db.LedgerAccounts.Add(ledger);
            db.AccountBalances.Add(AccountBalance.Create(ledger));
            db.FinancialAccounts.Add(account);
            await db.SaveChangesAsync(c); // rows must exist before they can be locked by the poster
            if (opening is not null)
            {
                await poster.PostAsync(opening, op, c);
            }

            return (account.Id, new AuditEntry(nameof(FinancialAccount), account.Id, new { account.Name, account.Type }));
        }, ct);
    }

    public async Task<CommandResult> UpdateAsync(UpdateAccountInput input, CancellationToken ct)
    {
        ctx.Require(Permission.ManageAccounts);
        return await runner.RunAsync("updateAccount", input.IdempotencyKey, input, async (op, c) =>
        {
            var account = await LoadForUpdateAsync(input.AccountId, input.ExpectedVersion, c);
            account.UpdateDetails(input.Name, input.Color, input.Icon);
            if (input.Name is not null)
            {
                await EnsureNameAvailableAsync(account.NameKey, account.Id, c);
            }

            if (input.Type is { } type)
            {
                var hasEntries = await HasNonOpeningEntriesAsync(account.LedgerAccountId, c);
                if (account.ChangeType(type, hasEntries))
                {
                    var ledger = await db.LedgerAccounts.SingleAsync(l => l.Id == account.LedgerAccountId, c);
                    ledger.ChangeKind(FinancialAccount.KindFor(type));
                }
            }

            if (input.InitialBalance is not null || input.OpeningDate is not null)
            {
                var firstSettlement = await db.Postings
                    .Where(p => p.LedgerAccountId == account.LedgerAccountId)
                    .Join(db.JournalEntries, p => p.JournalEntryId, e => e.Id, (p, e) => e)
                    .Where(e => e.Type != JournalEntryType.Opening && e.Type != JournalEntryType.OpeningAdjustment)
                    .Select(e => (DateOnly?)e.EffectiveDate)
                    .MinAsync(c);
                var drafts = account.ChangeOpening(
                    input.InitialBalance is { } ib ? new Money(ib, ctx.Currency) : null,
                    input.OpeningDate,
                    firstSettlement,
                    await OpeningBalancesLedgerIdAsync(c),
                    op.Today);
                await poster.PostAsync(drafts, op, c);
            }

            account.BumpVersion();
            return (account.Id, new AuditEntry(nameof(FinancialAccount), account.Id, new { input.Name, input.Type, input.OpeningDate, input.Color, input.Icon, initialBalanceChanged = input.InitialBalance is not null }));
        }, ct);
    }

    /// <summary>BR-007-08 evaluated under an exclusive lock on the account row.</summary>
    public async Task<CommandResult> ArchiveAsync(Guid accountId, int expectedVersion, CancellationToken ct)
    {
        ctx.Require(Permission.ManageAccounts);
        return await runner.RunAsync("archiveAccount", null, new { accountId, expectedVersion }, async (op, c) =>
        {
            var account = await LoadForUpdateAsync(accountId, expectedVersion, c);
            var balance = await db.AccountBalances.Where(b => b.LedgerAccountId == account.LedgerAccountId).Select(b => b.Balance).SingleAsync(c);
            var planned = await db.Transactions.CountAsync(t => t.Status == TransactionStatus.Planned && (t.AccountId == accountId || t.DestinationAccountId == accountId), c);
            var series = await db.RecurringSeries.CountAsync(s => s.Status == SeriesStatus.Active && s.AccountId == accountId, c);
            account.Archive(balance, planned, series, op.Now);
            account.BumpVersion();
            return (account.Id, new AuditEntry(nameof(FinancialAccount), account.Id, new { status = "ARCHIVED" }));
        }, ct);
    }

    public async Task<CommandResult> UnarchiveAsync(Guid accountId, int expectedVersion, CancellationToken ct)
    {
        ctx.Require(Permission.ManageAccounts);
        return await runner.RunAsync("unarchiveAccount", null, new { accountId, expectedVersion }, async (op, c) =>
        {
            var account = await LoadForUpdateAsync(accountId, expectedVersion, c);
            account.Unarchive();
            await EnsureNameAvailableAsync(account.NameKey, account.Id, c);
            account.BumpVersion();
            return (account.Id, new AuditEntry(nameof(FinancialAccount), account.Id, new { status = "ACTIVE" }));
        }, ct);
    }

    private async Task<FinancialAccount> LoadForUpdateAsync(Guid id, int expectedVersion, CancellationToken ct)
    {
        await store.LockEntitiesAsync(ctx.WorkspaceId, [id], [], exclusive: true, ct);
        var account = await db.FinancialAccounts.SingleOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Conta", "accountId");
        if (account.Version != expectedVersion)
        {
            throw new ConcurrencyConflictException(account.Version);
        }

        return account;
    }

    private async Task EnsureNameAvailableAsync(string nameKey, Guid? exceptId, CancellationToken ct)
    {
        if (await db.FinancialAccounts.AnyAsync(a => a.NameKey == nameKey && a.Status == ResourceStatus.Active && a.Id != exceptId, ct))
        {
            throw new BusinessRuleException(ErrorCodes.AccountNameTaken, "Já existe uma conta ativa com este nome.", "name");
        }
    }

    private Task<bool> HasNonOpeningEntriesAsync(Guid ledgerId, CancellationToken ct) =>
        db.Postings.Where(p => p.LedgerAccountId == ledgerId)
            .Join(db.JournalEntries, p => p.JournalEntryId, e => e.Id, (p, e) => e.Type)
            .AnyAsync(t => t != JournalEntryType.Opening && t != JournalEntryType.OpeningAdjustment, ct);

    private Task<Guid> OpeningBalancesLedgerIdAsync(CancellationToken ct) =>
        db.LedgerAccounts.Where(l => l.SystemCode == LedgerAccount.OpeningBalancesCode).Select(l => l.Id).SingleAsync(ct);
}
