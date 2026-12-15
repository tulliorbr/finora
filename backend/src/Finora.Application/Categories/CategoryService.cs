using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Domain.Accounts;
using Finora.Domain.Categories;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Recurrence;
using Finora.Domain.Transactions;
using Finora.Domain.Workspaces;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Categories;

public sealed record CreateCategoryInput(CategoryKind Kind, string Name, Guid? ParentId, string? Color, string? Icon);

public sealed record UpdateCategoryInput(Guid CategoryId, int ExpectedVersion, string? Name, Guid? ParentId, bool MoveToRoot, string? Color, string? Icon);

/// <summary>Category use cases (SPEC-008).</summary>
public sealed class CategoryService(IFinoraDb db, ILedgerStore store, RequestContext ctx, CommandRunner runner)
{
    public async Task<CommandResult> CreateAsync(CreateCategoryInput input, CancellationToken ct)
    {
        ctx.Require(Permission.ManageCategories);
        return await runner.RunAsync("createCategory", null, input, async (op, c) =>
        {
            if (await db.Categories.CountAsync(c) >= Category.MaxPerWorkspace)
            {
                throw new BusinessRuleException(ErrorCodes.LimitExceeded, $"Limite de {Category.MaxPerWorkspace} categorias atingido.");
            }

            var parent = input.ParentId is { } pid ? await FindAsync(pid, "parentId", c) : null;
            var (category, ledger) = Category.Create(ctx.WorkspaceId, input.Kind, input.Name, parent, input.Color, input.Icon);
            await EnsureNameAvailableAsync(category, c);
            db.LedgerAccounts.Add(ledger);
            db.AccountBalances.Add(AccountBalance.Create(ledger));
            db.Categories.Add(category);
            return (category.Id, new AuditEntry(nameof(Category), category.Id, new { category.Name, category.Kind, category.ParentId }));
        }, ct);
    }

    public async Task<CommandResult> UpdateAsync(UpdateCategoryInput input, CancellationToken ct)
    {
        ctx.Require(Permission.ManageCategories);
        return await runner.RunAsync("updateCategory", null, input, async (op, c) =>
        {
            var category = await LoadForUpdateAsync(input.CategoryId, input.ExpectedVersion, c);
            category.UpdateDetails(input.Name, input.Color, input.Icon);
            if (input.ParentId is not null || input.MoveToRoot)
            {
                var parent = input.ParentId is { } pid ? await FindAsync(pid, "parentId", c) : null;
                var hasChildren = await db.Categories.AnyAsync(x => x.ParentId == category.Id, c);
                category.MoveTo(parent, hasChildren);
            }

            await EnsureNameAvailableAsync(category, c);
            category.BumpVersion();
            return (category.Id, new AuditEntry(nameof(Category), category.Id, new { input.Name, input.ParentId, input.MoveToRoot }));
        }, ct);
    }

    /// <summary>BR-008-06: no planned transactions or active series in the category or its children; cascades to children.</summary>
    public async Task<CommandResult> ArchiveAsync(Guid categoryId, int expectedVersion, CancellationToken ct)
    {
        ctx.Require(Permission.ManageCategories);
        return await runner.RunAsync("archiveCategory", null, new { categoryId, expectedVersion }, async (op, c) =>
        {
            var category = await LoadForUpdateAsync(categoryId, expectedVersion, c);
            var children = await db.Categories.Where(x => x.ParentId == categoryId).ToListAsync(c);
            var ids = children.Select(x => x.Id).Append(categoryId).ToArray();
            await store.LockEntitiesAsync(ctx.WorkspaceId, [], ids, exclusive: true, c);
            var planned = await db.Transactions.CountAsync(t => t.Status == TransactionStatus.Planned && t.CategoryId != null && ids.Contains(t.CategoryId.Value), c);
            var series = await db.RecurringSeries.CountAsync(s => s.Status == SeriesStatus.Active && ids.Contains(s.CategoryId), c);
            if (planned > 0 || series > 0)
            {
                throw new BusinessRuleException(ErrorCodes.CategoryInUse, $"Categoria em uso por {planned} movimentação(ões) prevista(s) e {series} recorrência(s) ativa(s).");
            }

            category.Archive();
            category.BumpVersion();
            foreach (var child in children)
            {
                child.ArchiveAsChild();
            }

            return (category.Id, new AuditEntry(nameof(Category), category.Id, new { status = "ARCHIVED", children = children.Count }));
        }, ct);
    }

    public async Task<CommandResult> UnarchiveAsync(Guid categoryId, int expectedVersion, CancellationToken ct)
    {
        ctx.Require(Permission.ManageCategories);
        return await runner.RunAsync("unarchiveCategory", null, new { categoryId, expectedVersion }, async (op, c) =>
        {
            var category = await LoadForUpdateAsync(categoryId, expectedVersion, c);
            var parent = category.ParentId is { } pid ? await db.Categories.SingleAsync(x => x.Id == pid, c) : null;
            category.Unarchive(parent);
            await EnsureNameAvailableAsync(category, c);
            category.BumpVersion();
            return (category.Id, new AuditEntry(nameof(Category), category.Id, new { status = "ACTIVE" }));
        }, ct);
    }

    private async Task<Category> LoadForUpdateAsync(Guid id, int expectedVersion, CancellationToken ct)
    {
        await store.LockEntitiesAsync(ctx.WorkspaceId, [], [id], exclusive: true, ct);
        var category = await FindAsync(id, "categoryId", ct);
        if (category.Version != expectedVersion)
        {
            throw new ConcurrencyConflictException(category.Version);
        }

        return category;
    }

    private async Task<Category> FindAsync(Guid id, string field, CancellationToken ct) =>
        await db.Categories.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Categoria", field);

    private async Task EnsureNameAvailableAsync(Category category, CancellationToken ct)
    {
        var taken = await db.Categories.AnyAsync(
            x => x.Id != category.Id && x.Kind == category.Kind && x.ParentId == category.ParentId && x.NameKey == category.NameKey && x.Status == ResourceStatus.Active,
            ct);
        if (taken)
        {
            throw new BusinessRuleException(ErrorCodes.CategoryNameTaken, "Já existe uma categoria ativa com este nome neste nível.", "name");
        }
    }
}
