using Finora.Application.Abstractions;
using Finora.Application.Accounts;
using Finora.Application.Categories;
using Finora.Application.Common;
using Finora.Application.Recurrence;
using Finora.Application.Transactions;
using Finora.Application.Workspaces;
using Finora.Domain.Accounts;
using Finora.Domain.Categories;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;
using Finora.Domain.Workspaces;
using Microsoft.EntityFrameworkCore;

namespace Finora.Api.GraphQL;

public sealed record CreatedInvitationResult(Guid InvitationId, string Token, DateTimeOffset ExpiresAt);

public sealed record AcceptedInvitation(Guid WorkspaceId);

public sealed record Done(Guid Id);

/// <summary>
/// Mutations follow <c>verbNoun(input: VerbNounInput!): VerbNounPayload!</c> with domain errors in the payload (SPEC-012 §2/§5.1).
/// Money-moving mutations take an <c>idempotencyKey</c> (BR-011-50).
/// </summary>
public sealed class Mutation
{
    // ---------------- workspaces / members ----------------

    [DomainErrors]
    public async Task<WorkspaceView> CreateWorkspace([Service] WorkspaceService s, [Service] RequestContext ctx, string name, string? currency, string? timeZone, CancellationToken ct)
    {
        var id = await s.CreateWorkspaceAsync(ctx.UserId, name, currency, timeZone, ct);
        var info = await s.ResolveAsync(ctx.UserId, id, ct) ?? throw new InvalidOperationException("workspace not visible after creation");
        return new WorkspaceView(info.Id, info.Name, info.Currency, info.TimeZone, info.Role);
    }

    [DomainErrors]
    public async Task<WorkspaceView> UpdateWorkspace([Service] WorkspaceService s, [Service] RequestContext ctx, int expectedVersion, string? name, string? timeZone, string? currency, CancellationToken ct)
    {
        await s.UpdateWorkspaceAsync(name, timeZone, currency, expectedVersion, ct);
        var info = await s.ResolveAsync(ctx.UserId, ctx.WorkspaceId, ct) ?? throw new InvalidOperationException();
        return new WorkspaceView(info.Id, info.Name, info.Currency, info.TimeZone, info.Role);
    }

    [DomainErrors]
    public async Task<CreatedInvitationResult> CreateInvitation([Service] WorkspaceService s, WorkspaceRole role, CancellationToken ct)
    {
        var inv = await s.CreateInvitationAsync(role, ct);
        return new CreatedInvitationResult(inv.InvitationId, inv.Token, inv.ExpiresAt);
    }

    [DomainErrors]
    public async Task<Done> RevokeInvitation([Service] WorkspaceService s, Guid invitationId, CancellationToken ct)
    {
        await s.RevokeInvitationAsync(invitationId, ct);
        return new Done(invitationId);
    }

    [DomainErrors]
    public async Task<AcceptedInvitation> AcceptInvitation([Service] WorkspaceService s, [Service] RequestContext ctx, string token, CancellationToken ct) =>
        new(await s.AcceptInvitationAsync(ctx.UserId, token, ct));

    [DomainErrors]
    public async Task<Done> ChangeMemberRole([Service] WorkspaceService s, Guid membershipId, WorkspaceRole role, CancellationToken ct)
    {
        await s.ChangeMemberRoleAsync(membershipId, role, ct);
        return new Done(membershipId);
    }

    [DomainErrors]
    public async Task<Done> RemoveMember([Service] WorkspaceService s, Guid membershipId, CancellationToken ct)
    {
        await s.RemoveMemberAsync(membershipId, ct);
        return new Done(membershipId);
    }

    [DomainErrors]
    public async Task<Done> LeaveWorkspace([Service] WorkspaceService s, [Service] RequestContext ctx, CancellationToken ct)
    {
        var id = ctx.WorkspaceId;
        await s.LeaveAsync(ct);
        return new Done(id);
    }

    // ---------------- accounts ----------------

    [DomainErrors]
    [GraphQLType<NonNullType<FinancialAccountType>>]
    public async Task<FinancialAccount> CreateAccount([Service] AccountService s, [Service] IFinoraDb db, Guid idempotencyKey, string name, AccountType type, decimal initialBalance, DateOnly? openingDate, string? color, string? icon, CancellationToken ct)
    {
        var r = await s.CreateAsync(new CreateAccountInput(idempotencyKey, name, type, initialBalance, openingDate, color, icon), ct);
        return await Load(db.FinancialAccounts, r.Id, ct);
    }

    [DomainErrors]
    [GraphQLType<NonNullType<FinancialAccountType>>]
    public async Task<FinancialAccount> UpdateAccount([Service] AccountService s, [Service] IFinoraDb db, Guid idempotencyKey, Guid accountId, int expectedVersion, string? name, AccountType? type, decimal? initialBalance, DateOnly? openingDate, string? color, string? icon, CancellationToken ct)
    {
        var r = await s.UpdateAsync(new UpdateAccountInput(idempotencyKey, accountId, expectedVersion, name, type, initialBalance, openingDate, color, icon), ct);
        return await Load(db.FinancialAccounts, r.Id, ct);
    }

    [DomainErrors]
    [GraphQLType<NonNullType<FinancialAccountType>>]
    public async Task<FinancialAccount> ArchiveAccount([Service] AccountService s, [Service] IFinoraDb db, Guid accountId, int expectedVersion, CancellationToken ct) =>
        await Load(db.FinancialAccounts, (await s.ArchiveAsync(accountId, expectedVersion, ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<FinancialAccountType>>]
    public async Task<FinancialAccount> UnarchiveAccount([Service] AccountService s, [Service] IFinoraDb db, Guid accountId, int expectedVersion, CancellationToken ct) =>
        await Load(db.FinancialAccounts, (await s.UnarchiveAsync(accountId, expectedVersion, ct)).Id, ct);

    // ---------------- categories ----------------

    [DomainErrors]
    [GraphQLType<NonNullType<CategoryType>>]
    public async Task<Category> CreateCategory([Service] CategoryService s, [Service] IFinoraDb db, CategoryKind kind, string name, Guid? parentId, string? color, string? icon, CancellationToken ct) =>
        await Load(db.Categories, (await s.CreateAsync(new CreateCategoryInput(kind, name, parentId, color, icon), ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<CategoryType>>]
    public async Task<Category> UpdateCategory([Service] CategoryService s, [Service] IFinoraDb db, Guid categoryId, int expectedVersion, string? name, Guid? parentId, bool? moveToRoot, string? color, string? icon, CancellationToken ct) =>
        await Load(db.Categories, (await s.UpdateAsync(new UpdateCategoryInput(categoryId, expectedVersion, name, parentId, moveToRoot ?? false, color, icon), ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<CategoryType>>]
    public async Task<Category> ArchiveCategory([Service] CategoryService s, [Service] IFinoraDb db, Guid categoryId, int expectedVersion, CancellationToken ct) =>
        await Load(db.Categories, (await s.ArchiveAsync(categoryId, expectedVersion, ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<CategoryType>>]
    public async Task<Category> UnarchiveCategory([Service] CategoryService s, [Service] IFinoraDb db, Guid categoryId, int expectedVersion, CancellationToken ct) =>
        await Load(db.Categories, (await s.UnarchiveAsync(categoryId, expectedVersion, ct)).Id, ct);

    // ---------------- transactions ----------------

    [DomainErrors]
    [GraphQLType<NonNullType<TransactionObjectType>>]
    public async Task<Transaction> CreateTransaction([Service] TransactionService s, [Service] IFinoraDb db, Guid idempotencyKey, TransactionType type, TransactionStatus status, string description, string? notes, decimal amount, Guid accountId, Guid categoryId, DateOnly? competenceDate, DateOnly? dueDate, DateOnly? settlementDate, CancellationToken ct) =>
        await Load(db.Transactions, (await s.CreateAsync(new CreateTransactionInput(idempotencyKey, type, status, description, notes, amount, accountId, categoryId, competenceDate, dueDate, settlementDate), ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<TransactionObjectType>>]
    public async Task<Transaction> CreateTransfer([Service] TransactionService s, [Service] IFinoraDb db, Guid idempotencyKey, TransactionStatus status, Guid fromAccountId, Guid toAccountId, decimal amount, string? description, string? notes, DateOnly? competenceDate, DateOnly? dueDate, DateOnly? settlementDate, CancellationToken ct) =>
        await Load(db.Transactions, (await s.CreateTransferAsync(new CreateTransferInput(idempotencyKey, status, fromAccountId, toAccountId, amount, description, notes, competenceDate, dueDate, settlementDate), ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<TransactionObjectType>>]
    public async Task<Transaction> SettleTransaction([Service] TransactionService s, [Service] IFinoraDb db, Guid idempotencyKey, Guid transactionId, int expectedVersion, DateOnly? settlementDate, decimal? amount, Guid? accountId, CancellationToken ct) =>
        await Load(db.Transactions, (await s.SettleAsync(new SettleTransactionInput(idempotencyKey, transactionId, expectedVersion, settlementDate, amount, accountId), ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<TransactionObjectType>>]
    public async Task<Transaction> CancelTransaction([Service] TransactionService s, [Service] IFinoraDb db, Guid idempotencyKey, Guid transactionId, int expectedVersion, string? reason, CancellationToken ct) =>
        await Load(db.Transactions, (await s.CancelAsync(new CancelTransactionInput(idempotencyKey, transactionId, expectedVersion, reason), ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<TransactionObjectType>>]
    public async Task<Transaction> UpdateTransaction([Service] TransactionService s, [Service] IFinoraDb db, Guid transactionId, int expectedVersion, SeriesEditScope? scope, string? description, string? notes, decimal? amount, Guid? accountId, Guid? categoryId, DateOnly? competenceDate, DateOnly? dueDate, CancellationToken ct) =>
        await Load(db.Transactions, (await s.UpdateAsync(new UpdateTransactionInput(transactionId, expectedVersion, scope ?? SeriesEditScope.This, description, notes, amount, accountId, categoryId, competenceDate, dueDate), ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<TransactionObjectType>>]
    public async Task<Transaction> ReverseTransaction([Service] TransactionService s, [Service] IFinoraDb db, Guid idempotencyKey, Guid transactionId, int expectedVersion, decimal? amount, DateOnly? reversalDate, string reason, CancellationToken ct) =>
        await Load(db.Transactions, (await s.ReverseAsync(new ReverseTransactionInput(idempotencyKey, transactionId, expectedVersion, amount, reversalDate, reason), ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<TransactionObjectType>>]
    public async Task<Transaction> AdjustTransaction([Service] TransactionService s, [Service] IFinoraDb db, Guid idempotencyKey, Guid transactionId, int expectedVersion, decimal? amount, Guid? accountId, Guid? destinationAccountId, DateOnly? settlementDate, DateOnly? competenceDate, string reason, CancellationToken ct) =>
        await Load(db.Transactions, (await s.AdjustAsync(new AdjustTransactionInput(idempotencyKey, transactionId, expectedVersion, amount, accountId, destinationAccountId, settlementDate, competenceDate, reason), ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<TransactionObjectType>>]
    public async Task<Transaction> ReclassifyTransaction([Service] TransactionService s, [Service] IFinoraDb db, Guid idempotencyKey, Guid transactionId, int expectedVersion, Guid categoryId, string? reason, CancellationToken ct) =>
        await Load(db.Transactions, (await s.ReclassifyAsync(new ReclassifyTransactionInput(idempotencyKey, transactionId, expectedVersion, categoryId, reason), ct)).Id, ct);

    // ---------------- recurrence ----------------

    [DomainErrors]
    [GraphQLType<NonNullType<RecurringSeriesType>>]
    public async Task<RecurringSeries> CreateRecurringSeries([Service] RecurrenceService s, [Service] IFinoraDb db, Guid idempotencyKey, TransactionType type, string description, string? notes, decimal amount, Guid accountId, Guid categoryId, RecurrenceFrequency frequency, int interval, DateOnly startDate, RecurrenceEndType endType, DateOnly? untilDate, int? occurrenceCount, CancellationToken ct) =>
        await Load(db.RecurringSeries, (await s.CreateAsync(new CreateRecurringSeriesInput(idempotencyKey, type, description, notes, amount, accountId, categoryId, frequency, interval, startDate, endType, untilDate, occurrenceCount), ct)).Id, ct);

    [DomainErrors]
    [GraphQLType<NonNullType<RecurringSeriesType>>]
    public async Task<RecurringSeries> EndRecurringSeries([Service] RecurrenceService s, [Service] IFinoraDb db, Guid seriesId, int expectedVersion, DateOnly lastDate, CancellationToken ct) =>
        await Load(db.RecurringSeries, (await s.EndAsync(seriesId, expectedVersion, lastDate, ct)).Id, ct);

    private static Task<T> Load<T>(DbSet<T> set, Guid id, CancellationToken ct)
        where T : class =>
        set.AsNoTracking().SingleAsync(e => EF.Property<Guid>(e, "Id") == id, ct);
}
