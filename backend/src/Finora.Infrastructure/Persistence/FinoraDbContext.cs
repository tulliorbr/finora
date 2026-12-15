using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Application.Imports;
using Finora.Application.Jobs;
using Finora.Domain.Accounts;
using Finora.Domain.Audit;
using Finora.Domain.Categories;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;
using Finora.Domain.Workspaces;
using Finora.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;

namespace Finora.Infrastructure.Persistence;

/// <summary>Single EF Core context (SPEC-006). Tenant entities are filtered by the request workspace (ADR-0008).</summary>
public sealed class FinoraDbContext(DbContextOptions<FinoraDbContext> options, ITenantProvider tenant)
    : IdentityUserContext<AppUser, Guid>(options), IFinoraDb
{
    private Guid TenantId => tenant.TenantWorkspaceId;

    public DbSet<Workspace> Workspaces => Set<Workspace>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<LedgerAccount> LedgerAccounts => Set<LedgerAccount>();

    public DbSet<FinancialAccount> FinancialAccounts => Set<FinancialAccount>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Transaction> Transactions => Set<Transaction>();

    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();

    public DbSet<Posting> Postings => Set<Posting>();

    public DbSet<AccountBalance> AccountBalances => Set<AccountBalance>();

    public DbSet<RecurringSeries> RecurringSeries => Set<RecurringSeries>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<IdempotencyRecord> IdempotencyKeys => Set<IdempotencyRecord>();

    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();

    public DbSet<ImportRow> ImportRows => Set<ImportRow>();

    public DbSet<ImportProfile> ImportProfiles => Set<ImportProfile>();

    public DbSet<BackgroundJob> BackgroundJobs => Set<BackgroundJob>();

    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg)
        {
            throw PostgresErrorTranslator.Translate(pg, ex);
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HavePrecision(19, 4);
        foreach (var enumType in new[]
                 {
                     typeof(WorkspaceRole), typeof(LedgerAccountKind), typeof(JournalEntryType), typeof(AccountType), typeof(ResourceStatus),
                     typeof(CategoryKind), typeof(TransactionType), typeof(TransactionStatus), typeof(TransactionOrigin), typeof(RecurrenceFrequency),
                     typeof(RecurrenceEndType), typeof(SeriesStatus), typeof(ImportStatus), typeof(ImportRowClassification), typeof(JobStatus),
                 })
        {
            b.Properties(enumType).HaveConversion<string>().HaveMaxLength(32);
        }
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.HasPostgresExtension("pg_trgm");

        b.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.Property(u => u.DisplayName).HasMaxLength(100);
        });
        b.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        b.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        b.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");

        b.Entity<Workspace>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Currency).HasMaxLength(3).IsFixedLength();
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.Ignore(x => x.CurrencyInfo);
            e.HasQueryFilter(x => x.Id == TenantId);
        });

        b.Entity<Membership>(e =>
        {
            Tenant(e);
            e.HasIndex(x => new { x.WorkspaceId, x.UserId }).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Version).IsConcurrencyToken();
        });

        b.Entity<Invitation>(e =>
        {
            Tenant(e);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LedgerAccount>(e =>
        {
            Tenant(e);
            e.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            e.Property(x => x.SystemCode).HasMaxLength(64);
            e.HasIndex(x => new { x.WorkspaceId, x.SystemCode }).IsUnique().HasFilter("system_code is not null");
            e.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AccountBalance>(e =>
        {
            Tenant(e);
            e.HasKey(x => x.LedgerAccountId);
            e.HasOne<LedgerAccount>().WithOne().HasForeignKey<AccountBalance>(x => new { x.WorkspaceId, x.LedgerAccountId })
                .HasPrincipalKey<LedgerAccount>(l => new { l.WorkspaceId, l.Id }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Version).IsConcurrencyToken();
        });

        b.Entity<FinancialAccount>(e =>
        {
            Tenant(e);
            e.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.NameKey).HasMaxLength(80);
            e.Property(x => x.Currency).HasMaxLength(3).IsFixedLength();
            e.Property(x => x.Color).HasMaxLength(7);
            e.Property(x => x.Icon).HasMaxLength(40);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => x.LedgerAccountId).IsUnique();
            e.HasIndex(x => new { x.WorkspaceId, x.NameKey }, "ux_financial_accounts_active_name").IsUnique().HasFilter("status = 'Active'");
            e.HasOne<LedgerAccount>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.LedgerAccountId })
                .HasPrincipalKey(l => new { l.WorkspaceId, l.Id }).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.IsActive);
        });

        b.Entity<Category>(e =>
        {
            Tenant(e);
            e.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.NameKey).HasMaxLength(60);
            e.Property(x => x.Color).HasMaxLength(7);
            e.Property(x => x.Icon).HasMaxLength(40);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => x.LedgerAccountId).IsUnique();
            e.HasIndex(x => new { x.WorkspaceId, x.Kind, x.ParentId, x.NameKey }, "ux_categories_active_name").IsUnique().AreNullsDistinct(false)
                .HasFilter("status = 'Active'");
            e.HasOne<LedgerAccount>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.LedgerAccountId })
                .HasPrincipalKey(l => new { l.WorkspaceId, l.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Category>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.ParentId })
                .HasPrincipalKey(p => new { p.WorkspaceId, p.Id }).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.IsActive);
        });

        b.Entity<Transaction>(e =>
        {
            Tenant(e);
            e.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            e.Property<long>("Seq").UseIdentityByDefaultColumn();
            e.HasIndex("Seq").IsUnique();
            e.Property(x => x.Description).HasMaxLength(200);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.CancelReason).HasMaxLength(500);
            e.Property(x => x.Currency).HasMaxLength(3).IsFixedLength();
            e.Property(x => x.ExternalId).HasMaxLength(100);
            e.Property(x => x.Fingerprint).HasMaxLength(64);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.Ignore(x => x.RemainingAmount);
            e.Ignore(x => x.HasLedgerEffect);
            e.Ignore(x => x.DebitLedgerId);
            e.Ignore(x => x.CreditLedgerId);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_transactions_amount_positive", "amount > 0");
                t.HasCheckConstraint("ck_transactions_reversed_range", "reversed_amount >= 0 and reversed_amount <= amount");
                t.HasCheckConstraint("ck_transactions_type_shape", "(type = 'Transfer' and category_id is null and destination_account_id is not null) or (type <> 'Transfer' and category_id is not null and destination_account_id is null)");
                t.HasCheckConstraint("ck_transactions_dates", "(status in ('Planned','Cancelled') and settlement_date is null and due_date is not null) or (status not in ('Planned','Cancelled') and settlement_date is not null)");
            });
            e.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.AccountId })
                .HasPrincipalKey(a => new { a.WorkspaceId, a.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.DestinationAccountId })
                .HasPrincipalKey(a => new { a.WorkspaceId, a.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Category>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.CategoryId })
                .HasPrincipalKey(c => new { c.WorkspaceId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.SeriesId, x.OccurrenceIndex }).IsUnique().HasFilter("series_id is not null");
            e.HasIndex(x => new { x.WorkspaceId, x.Status, x.DueDate });
            e.HasIndex(x => new { x.WorkspaceId, x.SettlementDate });
            e.HasIndex(x => new { x.WorkspaceId, x.AccountId });
            e.HasIndex(x => new { x.WorkspaceId, x.DestinationAccountId });
            e.HasIndex(x => new { x.WorkspaceId, x.CategoryId });
            e.HasIndex(x => new { x.WorkspaceId, x.AccountId, x.Fingerprint });
            e.HasIndex(x => new { x.WorkspaceId, x.AccountId, x.ExternalId });
            e.HasIndex(x => x.Description).HasMethod("gin").HasOperators("gin_trgm_ops");
        });

        b.Entity<JournalEntry>(e =>
        {
            Tenant(e);
            e.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.CorrelationId).HasMaxLength(64);
            e.HasMany(x => x.Postings).WithOne().HasForeignKey(p => new { p.WorkspaceId, p.JournalEntryId })
                .HasPrincipalKey(j => new { j.WorkspaceId, j.Id }).OnDelete(DeleteBehavior.Restrict);
            e.Navigation(x => x.Postings).UsePropertyAccessMode(PropertyAccessMode.Field);
            e.HasOne<Transaction>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.TransactionId })
                .HasPrincipalKey(t => new { t.WorkspaceId, t.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.FinancialAccountId })
                .HasPrincipalKey(a => new { a.WorkspaceId, a.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<JournalEntry>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.ReversesEntryId })
                .HasPrincipalKey(j => new { j.WorkspaceId, j.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.TransactionId);
            e.HasIndex(x => x.TransactionId, "ux_journal_entries_one_settlement").IsUnique().HasFilter("type = 'Settlement'");
        });

        b.Entity<Posting>(e =>
        {
            Tenant(e);
            e.Property(x => x.Currency).HasMaxLength(3).IsFixedLength();
            e.HasOne<LedgerAccount>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.LedgerAccountId })
                .HasPrincipalKey(l => new { l.WorkspaceId, l.Id }).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("ck_postings_amount_not_zero", "amount <> 0"));
            e.HasIndex(x => new { x.WorkspaceId, x.LedgerAccountId, x.EffectiveDate, x.Id });
            e.HasIndex(x => new { x.WorkspaceId, x.EffectiveDate }).IncludeProperties(x => new { x.LedgerAccountId, x.Amount });
            e.HasIndex(x => new { x.WorkspaceId, x.CompetenceDate }).IncludeProperties(x => new { x.LedgerAccountId, x.Amount });
        });

        b.Entity<RecurringSeries>(e =>
        {
            Tenant(e);
            e.Property(x => x.Description).HasMaxLength(200);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.Currency).HasMaxLength(3).IsFixedLength();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.Ignore(x => x.Rule);
            e.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.AccountId })
                .HasPrincipalKey(a => new { a.WorkspaceId, a.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Category>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.CategoryId })
                .HasPrincipalKey(c => new { c.WorkspaceId, c.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AuditEvent>(e =>
        {
            Tenant(e);
            e.Property(x => x.Operation).HasMaxLength(64);
            e.Property(x => x.EntityType).HasMaxLength(64);
            e.Property(x => x.CorrelationId).HasMaxLength(64);
            e.Property(x => x.Changes).HasColumnType("jsonb");
            e.HasIndex(x => new { x.WorkspaceId, x.EntityId });
        });

        b.Entity<IdempotencyRecord>(e =>
        {
            Tenant(e);
            e.HasKey(x => new { x.WorkspaceId, x.Key });
            e.Property(x => x.Operation).HasMaxLength(64);
            e.Property(x => x.RequestHash).HasMaxLength(64);
            e.HasIndex(x => x.CreatedAt);
        });

        b.Entity<ImportBatch>(e =>
        {
            Tenant(e);
            e.Property(x => x.FileName).HasMaxLength(255);
            e.Property(x => x.Detected).HasColumnType("jsonb");
            e.Property(x => x.Mapping).HasColumnType("jsonb");
            e.Property(x => x.Sample).HasColumnType("jsonb");
            e.Property(x => x.Error).HasMaxLength(1000);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.WorkspaceId, x.AccountId })
                .HasPrincipalKey(a => new { a.WorkspaceId, a.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.WorkspaceId, x.CreatedAt });
        });

        b.Entity<ImportRow>(e =>
        {
            Tenant(e);
            e.Property(x => x.Raw).HasColumnType("jsonb");
            e.Property(x => x.Description).HasMaxLength(200);
            e.Property(x => x.ExternalId).HasMaxLength(100);
            e.Property(x => x.Fingerprint).HasMaxLength(64);
            e.Property(x => x.Error).HasMaxLength(300);
            e.HasIndex(x => new { x.BatchId, x.LineNumber });
            e.HasOne<ImportBatch>().WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ImportProfile>(e =>
        {
            Tenant(e);
            e.Property(x => x.HeaderSignature).HasMaxLength(64);
            e.Property(x => x.Mapping).HasColumnType("jsonb");
            e.HasIndex(x => new { x.WorkspaceId, x.AccountId, x.HeaderSignature }).IsUnique();
        });

        b.Entity<BackgroundJob>(e =>
        {
            e.Property(x => x.Kind).HasMaxLength(64);
            e.Property(x => x.Payload).HasColumnType("jsonb");
            e.Property(x => x.LastError).HasMaxLength(2000);
            e.HasIndex(x => new { x.Status, x.RunAfter });
        });

        b.Entity<WebhookEvent>(e =>
        {
            e.HasKey(x => new { x.Provider, x.EventId });
            e.Property(x => x.Provider).HasMaxLength(64);
            e.Property(x => x.EventId).HasMaxLength(128);
            e.Property(x => x.Payload).HasColumnType("jsonb");
            e.Property(x => x.Status).HasMaxLength(32);
        });
    }

    private void Tenant<T>(EntityTypeBuilder<T> e)
        where T : class
    {
        e.HasQueryFilter(x => EF.Property<Guid>(x, "WorkspaceId") == TenantId);
    }
}

/// <summary>Maps PostgreSQL errors to domain/transient exceptions (unique names → spec codes).</summary>
internal static class PostgresErrorTranslator
{
    public static Exception Translate(PostgresException pg, Exception original) => pg.SqlState switch
    {
        PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.LockNotAvailable
            => new TransientDbException(pg.SqlState, original),
        PostgresErrorCodes.UniqueViolation => pg.ConstraintName switch
        {
            "ux_financial_accounts_active_name" => new BusinessRuleException(ErrorCodes.AccountNameTaken, "Já existe uma conta ativa com este nome.", "name"),
            "ux_categories_active_name" => new BusinessRuleException(ErrorCodes.CategoryNameTaken, "Já existe uma categoria ativa com este nome neste nível.", "name"),
            "ix_memberships_workspace_id_user_id" => new BusinessRuleException(ErrorCodes.AlreadyMember, "Usuário já é membro do workspace."),
            "ux_journal_entries_one_settlement" => new BusinessRuleException(ErrorCodes.InvalidStateTransition, "Movimentação já liquidada."),
            _ => original,
        },
        PostgresErrorCodes.CheckViolation => new InvalidOperationException($"{ErrorCodes.LedgerInvariantViolation}: {pg.ConstraintName}", original),
        _ => original,
    };
}
