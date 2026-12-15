using Finora.Application.Common;
using Finora.Application.Imports;
using Finora.Application.Jobs;
using Finora.Domain.Accounts;
using Finora.Domain.Audit;
using Finora.Domain.Categories;
using Finora.Domain.Ledger;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;
using Finora.Domain.Workspaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Finora.Application.Abstractions;

/// <summary>
/// Persistence boundary used by use cases (ADR-0002). Tenant entities are filtered by the current workspace.
/// </summary>
public interface IFinoraDb
{
    DbSet<Workspace> Workspaces { get; }

    DbSet<Membership> Memberships { get; }

    DbSet<Invitation> Invitations { get; }

    DbSet<LedgerAccount> LedgerAccounts { get; }

    DbSet<FinancialAccount> FinancialAccounts { get; }

    DbSet<Category> Categories { get; }

    DbSet<Transaction> Transactions { get; }

    DbSet<JournalEntry> JournalEntries { get; }

    DbSet<Posting> Postings { get; }

    DbSet<AccountBalance> AccountBalances { get; }

    DbSet<RecurringSeries> RecurringSeries { get; }

    DbSet<AuditEvent> AuditEvents { get; }

    DbSet<IdempotencyRecord> IdempotencyKeys { get; }

    DbSet<ImportBatch> ImportBatches { get; }

    DbSet<ImportRow> ImportRows { get; }

    DbSet<ImportProfile> ImportProfiles { get; }

    DbSet<BackgroundJob> BackgroundJobs { get; }

    DbSet<WebhookEvent> WebhookEvents { get; }

    DatabaseFacade Database { get; }

    ChangeTracker ChangeTracker { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Row-locking and balance SQL that EF Core cannot express (BR-011-34, BR-011-61). Implemented in Infrastructure.</summary>
public interface ILedgerStore
{
    /// <summary>Locks financial account and category rows owning the given ledger accounts (FOR UPDATE, ascending id) and returns their state.</summary>
    Task<IReadOnlyList<LedgerTargetState>> LockTargetsAsync(Guid workspaceId, IReadOnlyCollection<Guid> ledgerAccountIds, CancellationToken ct);

    /// <summary>Locks financial account/category rows by entity id. Shared lock is used when creating planned transactions (INV-09).</summary>
    Task LockEntitiesAsync(Guid workspaceId, IReadOnlyCollection<Guid> accountIds, IReadOnlyCollection<Guid> categoryIds, bool exclusive, CancellationToken ct);

    /// <summary>Locks balance rows in ascending order and applies the deltas atomically.</summary>
    Task ApplyBalanceDeltasAsync(Guid workspaceId, IReadOnlyDictionary<Guid, decimal> deltas, CancellationToken ct);

    /// <summary>Inserts the idempotency row; returns false when the key already exists (waits for concurrent holders).</summary>
    Task<bool> TryInsertIdempotencyKeyAsync(Guid workspaceId, Guid key, string operation, string requestHash, Guid userId, DateTimeOffset now, CancellationToken ct);

    /// <summary>Locks a transaction row (FOR UPDATE) before loading it for a command.</summary>
    Task LockTransactionAsync(Guid workspaceId, Guid transactionId, CancellationToken ct);
}

public enum LedgerTargetKind
{
    FinancialAccount,
    Category,
    System,
}

public sealed record LedgerTargetState(Guid LedgerAccountId, LedgerTargetKind Kind, Guid? EntityId, bool IsActive);

/// <summary>Read access to user profiles (Identity lives in Infrastructure).</summary>
public interface IUserDirectory
{
    Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);

    Task<UserSummary?> FindByEmailAsync(string email, CancellationToken ct);
}

public sealed record UserSummary(Guid Id, string DisplayName, string Email);

/// <summary>Raised by Infrastructure for deadlocks/serialization failures so the command runner can retry (BR-011-63).</summary>
public sealed class TransientDbException(string message, Exception inner) : Exception(message, inner);
