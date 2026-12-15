using Finora.Domain.Accounts;
using Finora.Domain.Common;
using Finora.Domain.Ledger;

namespace Finora.Domain.Categories;

public enum CategoryKind
{
    Income,
    Expense,
}

/// <summary>Income/expense classification (SPEC-008). Maps 1:1 to an Income/Expense ledger account.</summary>
public sealed class Category
{
    public const int MaxPerWorkspace = 500;

    private Category()
    {
        Name = string.Empty;
        NameKey = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid LedgerAccountId { get; private set; }

    public CategoryKind Kind { get; private set; }

    public string Name { get; private set; }

    public string NameKey { get; private set; }

    public Guid? ParentId { get; private set; }

    public string? Color { get; private set; }

    public string? Icon { get; private set; }

    public ResourceStatus Status { get; private set; }

    public bool IsSystemDefault { get; private set; }

    public int Version { get; private set; }

    public bool IsActive => Status == ResourceStatus.Active;

    public static LedgerAccountKind KindFor(CategoryKind kind) =>
        kind == CategoryKind.Income ? LedgerAccountKind.Income : LedgerAccountKind.Expense;

    public static (Category Category, LedgerAccount Ledger) Create(Guid workspaceId, CategoryKind kind, string name, Category? parent, string? color, string? icon, bool isSystemDefault = false)
    {
        ValidateParent(kind, parent);
        var ledger = LedgerAccount.Create(workspaceId, KindFor(kind));
        var trimmed = Guard.Text(name, "name", 1, 60);
        var category = new Category
        {
            Id = Ids.New(),
            WorkspaceId = workspaceId,
            LedgerAccountId = ledger.Id,
            Kind = kind,
            Name = trimmed,
            NameKey = Common.NameKey.From(trimmed),
            ParentId = parent?.Id,
            Color = Guard.Color(color, "color"),
            Icon = Guard.OptionalText(icon, "icon", 40),
            Status = ResourceStatus.Active,
            IsSystemDefault = isSystemDefault,
            Version = 1,
        };
        return (category, ledger);
    }

    public void UpdateDetails(string? name, string? color, string? icon)
    {
        EnsureActive();
        if (name is not null)
        {
            Name = Guard.Text(name, "name", 1, 60);
            NameKey = Common.NameKey.From(Name);
        }

        if (color is not null)
        {
            Color = Guard.Color(color, "color");
        }

        if (icon is not null)
        {
            Icon = Guard.OptionalText(icon, "icon", 40);
        }
    }

    /// <summary>BR-008-01/02/05: hierarchy is presentation only; moving creates no entries.</summary>
    public void MoveTo(Category? newParent, bool hasChildren)
    {
        EnsureActive();
        if (newParent is not null && newParent.Id == Id)
        {
            throw new BusinessRuleException(ErrorCodes.CategoryMaxDepth, "Uma categoria não pode ser pai de si mesma.", "parentId");
        }

        if (newParent is not null && hasChildren)
        {
            throw new BusinessRuleException(ErrorCodes.CategoryMaxDepth, "Uma categoria com subcategorias não pode virar subcategoria.", "parentId");
        }

        ValidateParent(Kind, newParent);
        ParentId = newParent?.Id;
    }

    public void Archive()
    {
        if (!IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.AlreadyArchived, "A categoria já está arquivada.");
        }

        Status = ResourceStatus.Archived;
    }

    /// <summary>Cascade from parent archive (BR-008-06).</summary>
    public void ArchiveAsChild()
    {
        if (IsActive)
        {
            Status = ResourceStatus.Archived;
            Version++;
        }
    }

    public void Unarchive(Category? parent)
    {
        if (IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.NotArchived, "A categoria não está arquivada.");
        }

        if (parent is not null && !parent.IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.ParentArchived, "Reative a categoria pai antes.", "parentId");
        }

        Status = ResourceStatus.Active;
    }

    public void EnsureActive()
    {
        if (!IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.CategoryArchived, "A categoria está arquivada.", "categoryId");
        }
    }

    public void BumpVersion() => Version++;

    private static void ValidateParent(CategoryKind kind, Category? parent)
    {
        if (parent is null)
        {
            return;
        }

        if (parent.ParentId is not null)
        {
            throw new BusinessRuleException(ErrorCodes.CategoryMaxDepth, "Subcategorias permitem no máximo dois níveis.", "parentId");
        }

        if (parent.Kind != kind)
        {
            throw new BusinessRuleException(ErrorCodes.CategoryKindMismatch, "A subcategoria deve ter o mesmo tipo da categoria pai.", "parentId");
        }

        if (!parent.IsActive)
        {
            throw new BusinessRuleException(ErrorCodes.ParentArchived, "A categoria pai está arquivada.", "parentId");
        }
    }
}

/// <summary>Default pt-BR categories (BR-008-11).</summary>
public static class DefaultCategories
{
    public static readonly IReadOnlyList<(CategoryKind Kind, string Name, string[] Children)> Set =
    [
        (CategoryKind.Income, "Salário", []),
        (CategoryKind.Income, "Rendimentos", []),
        (CategoryKind.Income, "Vendas e serviços", []),
        (CategoryKind.Income, "Reembolsos", []),
        (CategoryKind.Income, OtherIncome, []),
        (CategoryKind.Expense, "Moradia", ["Aluguel", "Condomínio", "Energia", "Água", "Internet"]),
        (CategoryKind.Expense, "Alimentação", ["Mercado", "Restaurantes"]),
        (CategoryKind.Expense, "Transporte", ["Combustível", "Transporte público"]),
        (CategoryKind.Expense, "Saúde", []),
        (CategoryKind.Expense, "Educação", []),
        (CategoryKind.Expense, "Lazer", []),
        (CategoryKind.Expense, "Compras", []),
        (CategoryKind.Expense, "Impostos e taxas", []),
        (CategoryKind.Expense, "Tarifas bancárias", []),
        (CategoryKind.Expense, OtherExpense, []),
    ];

    public const string OtherIncome = "Outras receitas";
    public const string OtherExpense = "Outras despesas";
}
