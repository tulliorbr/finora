using Finora.Domain.Accounts;
using Finora.Domain.Categories;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Monetary;

namespace Finora.Domain.Tests;

public class AccountAndCategoryTests
{
    private static readonly Guid Equity = Guid.CreateVersion7();

    [Fact]
    [Trait("AC", "AC-007-01")]
    public void AC_007_01_Initial_balance_creates_balanced_opening_entry()
    {
        var (acc, ledger, opening) = FinancialAccount.Create(T.Ws, "Conta Corrente", AccountType.Checking, Currency.BRL, T.M(1000m), null, null, null, Equity, T.Today, T.Ctx.Now);
        Assert.Equal(LedgerAccountKind.Asset, ledger.Kind);
        Assert.NotNull(opening);
        opening.EnsureBalanced();
        Assert.Contains(new PostingDraft(acc.LedgerAccountId, 1000m), opening.Postings);
        Assert.Contains(new PostingDraft(Equity, -1000m), opening.Postings);
    }

    [Fact]
    [Trait("AC", "AC-007-02")]
    public void AC_007_02_Zero_initial_balance_has_no_entry() =>
        Assert.Null(FinancialAccount.Create(T.Ws, "Carteira", AccountType.Cash, Currency.BRL, T.M(0m), null, null, null, Equity, T.Today, T.Ctx.Now).Opening);

    [Fact]
    [Trait("AC", "AC-007-03")]
    public void AC_007_03_Changing_initial_balance_posts_the_difference()
    {
        var (acc, _, _) = FinancialAccount.Create(T.Ws, "CC", AccountType.Checking, Currency.BRL, T.M(1000m), null, null, null, Equity, T.Today, T.Ctx.Now);
        var drafts = acc.ChangeOpening(T.M(1200m), null, null, Equity, T.Today);
        var d = Assert.Single(drafts);
        Assert.Equal(JournalEntryType.OpeningAdjustment, d.Type);
        Assert.Contains(new PostingDraft(acc.LedgerAccountId, 200m), d.Postings);
    }

    [Fact]
    public void Credit_card_is_a_liability() =>
        Assert.Equal(LedgerAccountKind.Liability, FinancialAccount.Create(T.Ws, "Cartão", AccountType.CreditCard, Currency.BRL, T.M(0m), null, null, null, Equity, T.Today, T.Ctx.Now).Ledger.Kind);

    [Fact]
    [Trait("AC", "AC-007-05")]
    public void AC_007_05_Archive_preconditions()
    {
        var (acc, _, _) = FinancialAccount.Create(T.Ws, "CC", AccountType.Checking, Currency.BRL, T.M(0m), null, null, null, Equity, T.Today, T.Ctx.Now);
        Assert.Equal(ErrorCodes.AccountBalanceNotZero, Assert.Throws<BusinessRuleException>(() => acc.Archive(0.01m, 0, 0, T.Ctx.Now)).Code);
        Assert.Equal(ErrorCodes.AccountHasPlannedTransactions, Assert.Throws<BusinessRuleException>(() => acc.Archive(0m, 1, 0, T.Ctx.Now)).Code);
        Assert.Equal(ErrorCodes.AccountHasActiveSeries, Assert.Throws<BusinessRuleException>(() => acc.Archive(0m, 0, 1, T.Ctx.Now)).Code);
        acc.Archive(0m, 0, 0, T.Ctx.Now);
        Assert.Equal(ResourceStatus.Archived, acc.Status);
        acc.Unarchive();
        Assert.True(acc.IsActive);
    }

    [Fact]
    [Trait("AC", "AC-007-11")]
    public void AC_007_11_Nature_change_with_entries_is_rejected()
    {
        var (acc, _, _) = FinancialAccount.Create(T.Ws, "CC", AccountType.Checking, Currency.BRL, T.M(0m), null, null, null, Equity, T.Today, T.Ctx.Now);
        Assert.Equal(ErrorCodes.AccountTypeChangeNotAllowed, Assert.Throws<BusinessRuleException>(() => acc.ChangeType(AccountType.CreditCard, true)).Code);
        Assert.False(acc.ChangeType(AccountType.Savings, true));
        Assert.True(acc.ChangeType(AccountType.CreditCard, false));
    }

    [Fact]
    public void Opening_date_cannot_be_future() =>
        Assert.Equal(ErrorCodes.DateInFuture, Assert.Throws<ValidationException>(() => FinancialAccount.Create(T.Ws, "CC", AccountType.Checking, Currency.BRL, T.M(0m), T.Today.AddDays(1), null, null, Equity, T.Today, T.Ctx.Now)).Code);

    [Fact]
    [Trait("AC", "AC-008-02")]
    [Trait("AC", "AC-008-03")]
    public void AC_008_02_03_Category_hierarchy_rules()
    {
        var (root, _) = Category.Create(T.Ws, CategoryKind.Expense, "Alimentação", null, null, null);
        var (child, _) = Category.Create(T.Ws, CategoryKind.Expense, "Mercado", root, null, null);
        Assert.Equal(ErrorCodes.CategoryMaxDepth, Assert.Throws<BusinessRuleException>(() => Category.Create(T.Ws, CategoryKind.Expense, "Feira", child, null, null)).Code);
        Assert.Equal(ErrorCodes.CategoryKindMismatch, Assert.Throws<BusinessRuleException>(() => Category.Create(T.Ws, CategoryKind.Income, "Bônus", root, null, null)).Code);
        Assert.Equal(ErrorCodes.CategoryMaxDepth, Assert.Throws<BusinessRuleException>(() => root.MoveTo(child, hasChildren: true)).Code);
    }

    [Fact]
    [Trait("AC", "AC-008-05")]
    public void AC_008_05_Unarchive_child_requires_active_parent()
    {
        var (root, _) = Category.Create(T.Ws, CategoryKind.Expense, "Moradia", null, null, null);
        var (child, _) = Category.Create(T.Ws, CategoryKind.Expense, "Aluguel", root, null, null);
        root.Archive();
        child.ArchiveAsChild();
        Assert.Equal(ErrorCodes.ParentArchived, Assert.Throws<BusinessRuleException>(() => child.Unarchive(root)).Code);
    }

    [Theory]
    [InlineData("Conta Corrente", "CONTA CORRENTE")]
    [InlineData("  Água   e Luz ", "AGUA E LUZ")]
    [InlineData("Cartão", "CARTAO")]
    public void Name_key_ignores_case_accents_and_spacing(string input, string key) => Assert.Equal(key, NameKey.From(input));
}
