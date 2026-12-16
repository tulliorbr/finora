using System.Security.Cryptography;
using System.Text;
using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Domain.Audit;
using Finora.Domain.Categories;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Workspaces;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Workspaces;

public sealed record MembershipView(Guid WorkspaceId, string WorkspaceName, string Currency, string TimeZone, WorkspaceRole Role);

public sealed record MemberView(Guid MembershipId, Guid UserId, string DisplayName, string? Email, WorkspaceRole Role, DateTimeOffset JoinedAt);

public sealed record CreatedInvitation(Guid InvitationId, string Token, DateTimeOffset ExpiresAt);

/// <summary>Workspaces, memberships and invitations (SPEC-016 §4).</summary>
public sealed class WorkspaceService(IFinoraDb db, RequestContext ctx, WorkspaceClock clock, CommandRunner runner, IUserDirectory users)
{
    public const int MaxWorkspacesPerUser = 10;
    public const int MaxMembers = 20;

    /// <summary>Creates a workspace with its system ledger account, Owner membership and default categories (AC-016-01).</summary>
    public async Task<Guid> CreateWorkspaceAsync(Guid userId, string name, string? currency, string? timeZone, CancellationToken ct, bool ownTransaction = true)
    {
        var count = await db.Memberships.IgnoreQueryFilters().CountAsync(m => m.UserId == userId, ct);
        if (count >= MaxWorkspacesPerUser)
        {
            throw new BusinessRuleException(ErrorCodes.LimitExceeded, $"Limite de {MaxWorkspacesPerUser} workspaces por usuário atingido.");
        }

        var tx = ownTransaction ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var now = clock.Now;
            var ws = Workspace.Create(name, currency, timeZone, now);
            db.Workspaces.Add(ws);
            var equity = LedgerAccount.Create(ws.Id, LedgerAccountKind.Equity, LedgerAccount.OpeningBalancesCode);
            db.LedgerAccounts.Add(equity);
            db.AccountBalances.Add(AccountBalance.Create(equity));
            db.Memberships.Add(Membership.Create(ws.Id, userId, WorkspaceRole.Owner, now));
            foreach (var (kind, root, children) in DefaultCategories.Set)
            {
                var (parent, ledger) = Category.Create(ws.Id, kind, root, null, null, null, isSystemDefault: true);
                db.Categories.Add(parent);
                db.LedgerAccounts.Add(ledger);
                db.AccountBalances.Add(AccountBalance.Create(ledger));
                foreach (var child in children)
                {
                    var (c, cl) = Category.Create(ws.Id, kind, child, parent, null, null, isSystemDefault: true);
                    db.Categories.Add(c);
                    db.LedgerAccounts.Add(cl);
                    db.AccountBalances.Add(AccountBalance.Create(cl));
                }
            }

            db.AuditEvents.Add(AuditEvent.Create(ws.Id, userId, "createWorkspace", nameof(Workspace), ws.Id, null, ctx.CorrelationId, now));
            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }

            return ws.Id;
        }
        finally
        {
            if (tx is not null)
            {
                await tx.DisposeAsync();
            }
        }
    }

    public async Task<IReadOnlyList<MembershipView>> ListForUserAsync(Guid userId, CancellationToken ct) =>
        await db.Memberships.IgnoreQueryFilters()
            .Where(m => m.UserId == userId)
            .Join(db.Workspaces.IgnoreQueryFilters(), m => m.WorkspaceId, w => w.Id, (m, w) => new { w.Id, w.Name, w.Currency, w.TimeZone, m.Role })
            .OrderBy(v => v.Name)
            .Select(v => new MembershipView(v.Id, v.Name, v.Currency, v.TimeZone, v.Role))
            .ToListAsync(ct);

    /// <summary>Resolves the workspace context for a request; null when the user is not a member (→ NOT_FOUND).</summary>
    public async Task<WorkspaceInfo?> ResolveAsync(Guid userId, Guid workspaceId, CancellationToken ct) =>
        await db.Memberships.IgnoreQueryFilters()
            .Where(m => m.UserId == userId && m.WorkspaceId == workspaceId)
            .Join(db.Workspaces.IgnoreQueryFilters(), m => m.WorkspaceId, w => w.Id, (m, w) => new WorkspaceInfo(w.Id, w.Name, w.Currency, w.TimeZone, m.Role))
            .SingleOrDefaultAsync(ct);

    public async Task<Guid> UpdateWorkspaceAsync(string? name, string? timeZone, string? currency, int expectedVersion, CancellationToken ct)
    {
        ctx.Require(Permission.ManageWorkspace);
        var result = await runner.RunAsync("updateWorkspace", null, new { name, timeZone, currency }, async (op, c) =>
        {
            var ws = await db.Workspaces.SingleAsync(w => w.Id == ctx.WorkspaceId, c);
            if (ws.Version != expectedVersion)
            {
                throw new ConcurrencyConflictException(ws.Version);
            }

            var hasEntries = await db.JournalEntries.AnyAsync(c);
            ws.Update(name, timeZone, currency, hasEntries);
            return (ws.Id, new AuditEntry(nameof(Workspace), ws.Id, new { name, timeZone, currency }));
        }, ct);
        return result.Id;
    }

    public async Task<IReadOnlyList<MemberView>> MembersAsync(CancellationToken ct)
    {
        var members = await db.Memberships.OrderBy(m => m.CreatedAt).ToListAsync(ct);
        var profiles = await users.GetAsync(members.Select(m => m.UserId).ToArray(), ct);
        var showEmail = ctx.Role.Has(Permission.ViewMemberEmails);
        return members.Select(m =>
        {
            var p = profiles.GetValueOrDefault(m.UserId);
            return new MemberView(m.Id, m.UserId, p?.DisplayName ?? "—", showEmail ? p?.Email : null, m.Role, m.CreatedAt);
        }).ToList();
    }

    public async Task<CreatedInvitation> CreateInvitationAsync(WorkspaceRole role, CancellationToken ct)
    {
        RequireCanManage(role);
        if (await db.Memberships.CountAsync(ct) >= MaxMembers)
        {
            throw new BusinessRuleException(ErrorCodes.LimitExceeded, $"Limite de {MaxMembers} membros atingido.");
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Invitation? invitation = null;
        await runner.RunAsync("createInvitation", null, new { role }, (op, c) =>
        {
            invitation = Invitation.Create(ctx.WorkspaceId, HashToken(token), role, op.UserId, op.Now);
            db.Invitations.Add(invitation);
            return Task.FromResult((invitation.Id, new AuditEntry(nameof(Invitation), invitation.Id, new { role })));
        }, ct);
        return new CreatedInvitation(invitation!.Id, token, invitation.ExpiresAt);
    }

    public async Task RevokeInvitationAsync(Guid invitationId, CancellationToken ct)
    {
        ctx.Require(Permission.ManageMembers);
        await runner.RunAsync("revokeInvitation", null, new { invitationId }, async (op, c) =>
        {
            var inv = await db.Invitations.SingleOrDefaultAsync(i => i.Id == invitationId, c) ?? throw new NotFoundException("Convite");
            RequireCanManage(inv.Role);
            inv.Revoke(op.Now);
            return (inv.Id, new AuditEntry(nameof(Invitation), inv.Id));
        }, ct);
    }

    /// <summary>Accepting needs no workspace context: the token identifies it (BR-016-11).</summary>
    public async Task<Guid> AcceptInvitationAsync(Guid userId, string token, CancellationToken ct)
    {
        var hash = HashToken(token ?? string.Empty);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var inv = await db.Invitations.IgnoreQueryFilters().SingleOrDefaultAsync(i => i.TokenHash == hash, ct)
            ?? throw new BusinessRuleException(ErrorCodes.InvitationInvalid, "Convite inválido, expirado ou já utilizado.");
        var now = clock.Now;
        inv.Accept(userId, now);
        if (await db.Memberships.IgnoreQueryFilters().AnyAsync(m => m.WorkspaceId == inv.WorkspaceId && m.UserId == userId, ct))
        {
            throw new BusinessRuleException(ErrorCodes.AlreadyMember, "Você já é membro deste workspace.");
        }

        db.Memberships.Add(Membership.Create(inv.WorkspaceId, userId, inv.Role, now));
        db.AuditEvents.Add(AuditEvent.Create(inv.WorkspaceId, userId, "acceptInvitation", nameof(Invitation), inv.Id, null, ctx.CorrelationId, now));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return inv.WorkspaceId;
    }

    public async Task ChangeMemberRoleAsync(Guid membershipId, WorkspaceRole role, CancellationToken ct)
    {
        ctx.Require(Permission.ManageMembers);
        await runner.RunAsync("changeMemberRole", null, new { membershipId, role }, async (op, c) =>
        {
            var m = await db.Memberships.SingleOrDefaultAsync(x => x.Id == membershipId, c) ?? throw new NotFoundException("Membro");
            RequireCanManage(m.Role);
            RequireCanManage(role);
            if (m.Role == WorkspaceRole.Owner && role != WorkspaceRole.Owner)
            {
                await EnsureNotLastOwnerAsync(c);
            }

            m.ChangeRole(role);
            return (m.Id, new AuditEntry(nameof(Membership), m.Id, new { role }));
        }, ct);
    }

    public async Task RemoveMemberAsync(Guid membershipId, CancellationToken ct)
    {
        ctx.Require(Permission.ManageMembers);
        await runner.RunAsync("removeMember", null, new { membershipId }, async (op, c) =>
        {
            var m = await db.Memberships.SingleOrDefaultAsync(x => x.Id == membershipId, c) ?? throw new NotFoundException("Membro");
            RequireCanManage(m.Role);
            if (m.Role == WorkspaceRole.Owner)
            {
                await EnsureNotLastOwnerAsync(c);
            }

            db.Memberships.Remove(m);
            return (m.Id, new AuditEntry(nameof(Membership), m.Id));
        }, ct);
    }

    public async Task LeaveAsync(CancellationToken ct)
    {
        await runner.RunAsync("leaveWorkspace", null, new { }, async (op, c) =>
        {
            var m = await db.Memberships.SingleAsync(x => x.UserId == op.UserId, c);
            if (m.Role == WorkspaceRole.Owner)
            {
                await EnsureNotLastOwnerAsync(c);
            }

            db.Memberships.Remove(m);
            return (m.Id, new AuditEntry(nameof(Membership), m.Id));
        }, ct);
    }

    private async Task EnsureNotLastOwnerAsync(CancellationToken ct)
    {
        var owners = await db.Memberships.CountAsync(m => m.Role == WorkspaceRole.Owner, ct);
        if (owners <= 1)
        {
            throw new BusinessRuleException(ErrorCodes.LastOwner, "O workspace precisa de ao menos um proprietário.");
        }
    }

    private void RequireCanManage(WorkspaceRole target) =>
        ctx.Require(target is WorkspaceRole.Owner or WorkspaceRole.Admin ? Permission.ManageOwners : Permission.ManageMembers);

    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
