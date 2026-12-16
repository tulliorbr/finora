using Finora.Domain.Categories;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Transactions;

namespace Finora.Domain.Tests;

public class TransactionTests
{
    private static (Transaction Tx, JournalEntryDraft? Draft, AccountRef Acc, CategoryRef Cat) Expense(bool settled = true, decimal amount = 200m, DateOnly? due = null)
    {
        var acc = T.Account();
        var cat = T.Category(CategoryKind.Expense);
        var (tx, draft) = Transaction.CreateIncomeOrExpense(T.Ws, T.Brl, TransactionType.Expense, settled, "Mercado", null, T.M(amount), acc, cat, null, due, null, T.Ctx);
        return (tx, draft, acc, cat);
    }

    [Fact]
    [Trait("AC", "AC-009-01")]
    public void AC_009_01_Settled_expense_debits_category_and_credits_account()
    {
        var (tx, draft, acc, cat) = Expense();
        Assert.Equal(TransactionStatus.Settled, tx.Status);
        Assert.NotNull(draft);
        draft.EnsureBalanced();
        Assert.Contains(new PostingDraft(cat.LedgerAccountId, 200m), draft.Postings);
        Assert.Contains(new PostingDraft(acc.LedgerAccountId, -200m), draft.Postings);
        Assert.Equal(T.Today, draft.EffectiveDate);
        Assert.Equal(T.Today, tx.CompetenceDate);
    }

    [Fact]
    [Trait("AC", "AC-009-02")]
    public void AC_009_02_Planned_has_no_effect_and_requires_due_date()
    {
        var (tx, draft, _, _) = Expense(settled: false, due: T.Today.AddDays(10));
        Assert.Null(draft);
        Assert.Equal(TransactionStatus.Planned, tx.Status);
        Assert.Empty(tx.NetEffect());
        Assert.Equal(T.Today.AddDays(10), tx.CompetenceDate);

        var ex = Assert.Throws<ValidationException>(() => Expense(settled: false));
        Assert.Equal(ErrorCodes.DueDateRequired, ex.Code);
    }

    [Fact]
    [Trait("AC", "AC-009-03")]
    public void AC_009_03_Settle_with_different_amount_keeps_planned_amount_and_dates()
    {
        var (tx, _, acc, cat) = Expense(settled: false, due: new DateOnly(2026, 12, 10));
        var competence = tx.CompetenceDate;
        var draft = tx.Settle(new DateOnly(2026, 12, 12), T.M(210m), acc, cat, null, T.Ctx);
        Assert.Equal(210m, tx.Amount);
        Assert.Equal(200m, tx.PlannedAmount);
        Assert.Equal(new DateOnly(2026, 12, 12), tx.SettlementDate);
        Assert.Equal(new DateOnly(2026, 12, 10), tx.DueDate);
        Assert.Equal(competence, tx.CompetenceDate);
        Assert.Equal(new DateOnly(2026, 12, 12), draft.EffectiveDate);
        Assert.Equal(210m, draft.Postings.Max(p => p.Amount));
    }

    [Fact]
    [Trait("AC", "AC-009-04")]
    public void AC_009_04_Settlement_in_the_future_is_rejected()
    {
        var (tx, _, acc, cat) = Expense(settled: false, due: T.Today);
        var ex = Assert.Throws<ValidationException>(() => tx.Settle(T.Today.AddDays(1), null, acc, cat, null, T.Ctx));
        Assert.Equal(ErrorCodes.DateInFuture, ex.Code);
    }

    [Fact]
    [Trait("AC", "AC-009-05")]
    public void AC_009_05_Settling_twice_is_invalid()
    {
        var (tx, _, acc, cat) = Expense();
        var ex = Assert.Throws<BusinessRuleException>(() => tx.Settle(null, null, acc, cat, null, T.Ctx));
        Assert.Equal(ErrorCodes.InvalidStateTransition, ex.Code);
    }

    [Fact]
    [Trait("AC", "AC-009-06")]
    public void AC_009_06_Cancel_planned_then_settle_is_invalid()
    {
        var (tx, _, acc, cat) = Expense(settled: false, due: T.Today);
        tx.Cancel("não vou pagar", T.Ctx);
        Assert.Equal(TransactionStatus.Cancelled, tx.Status);
        Assert.Throws<BusinessRuleException>(() => tx.Settle(null, null, acc, cat, null, T.Ctx));
    }

    [Fact]
    [Trait("AC", "AC-009-07")]
    public void AC_009_07_Changing_amount_of_settled_requires_adjustment()
    {
        var (tx, _, _, _) = Expense();
        var ex = Assert.Throws<BusinessRuleException>(() => tx.Update(null, null, T.M(1m), null, null, null, null, T.Ctx));
        Assert.Equal(ErrorCodes.FieldRequiresAdjustment, ex.Code);
        tx.Update("Mercado do mês", "nota", null, null, null, null, null, T.Ctx);
        Assert.Equal("Mercado do mês", tx.Description);
    }

    [Fact]
    [Trait("AC", "AC-009-08")]
    public void AC_009_08_Income_category_on_expense_is_rejected()
    {
        var ex = Assert.Throws<BusinessRuleException>(() => Transaction.CreateIncomeOrExpense(T.Ws, T.Brl, TransactionType.Expense, true, "x", null, T.M(1), T.Account(), T.Category(CategoryKind.Income), null, null, null, T.Ctx));
        Assert.Equal(ErrorCodes.CategoryKindMismatch, ex.Code);
    }

    [Fact]
    [Trait("AC", "AC-009-09")]
    public void AC_009_09_Overdue_is_derived_from_due_date_before_today()
    {
        var (yesterday, _, _, _) = Expense(false, due: T.Today.AddDays(-1));
        var (today, _, _, _) = Expense(false, due: T.Today);
        Assert.True(yesterday.IsOverdue(T.Today));
        Assert.False(today.IsOverdue(T.Today));
    }

    [Fact]
    [Trait("AC", "AC-008-07")]
    public void Archived_account_or_category_is_rejected()
    {
        Assert.Equal(ErrorCodes.AccountArchived, Assert.Throws<BusinessRuleException>(() => Transaction.CreateIncomeOrExpense(T.Ws, T.Brl, TransactionType.Expense, true, "x", null, T.M(1), T.Account(false), T.Category(CategoryKind.Expense), null, null, null, T.Ctx)).Code);
        Assert.Equal(ErrorCodes.CategoryArchived, Assert.Throws<BusinessRuleException>(() => Transaction.CreateIncomeOrExpense(T.Ws, T.Brl, TransactionType.Expense, true, "x", null, T.M(1), T.Account(), T.Category(CategoryKind.Expense, false), null, null, null, T.Ctx)).Code);
    }

    [Fact]
    [Trait("AC", "AC-010-01")]
    public void AC_010_01_Transfer_credits_source_and_debits_destination()
    {
        var a = T.Account();
        var b = T.Account();
        var (tx, draft) = Transaction.CreateTransfer(T.Ws, T.Brl, true, null, null, T.M(300m), a, b, null, null, null, T.Ctx);
        Assert.Equal(Transaction.DefaultTransferDescription, tx.Description);
        Assert.Contains(new PostingDraft(b.LedgerAccountId, 300m), draft!.Postings);
        Assert.Contains(new PostingDraft(a.LedgerAccountId, -300m), draft.Postings);
        Assert.Null(tx.CategoryId);
    }

    [Fact]
    [Trait("AC", "AC-010-03")]
    public void AC_010_03_Transfer_to_same_account_is_rejected()
    {
        var a = T.Account();
        var ex = Assert.Throws<BusinessRuleException>(() => Transaction.CreateTransfer(T.Ws, T.Brl, true, null, null, T.M(1m), a, a, null, null, null, T.Ctx));
        Assert.Equal(ErrorCodes.SameAccountTransfer, ex.Code);
    }

    [Fact]
    [Trait("AC", "AC-010-04")]
    [Trait("AC", "AC-010-05")]
    public void AC_010_04_05_Partial_then_total_reversal()
    {
        var (tx, _, acc, cat) = Expense(amount: 200m);
        var r1 = tx.Reverse(T.M(50m), T.Today, "devolução parcial", T.Ctx);
        Assert.Equal(TransactionStatus.PartiallyReversed, tx.Status);
        Assert.Equal(150m, tx.RemainingAmount);
        Assert.Contains(new PostingDraft(acc.LedgerAccountId, 50m), r1.Postings);
        Assert.Contains(new PostingDraft(cat.LedgerAccountId, -50m), r1.Postings);
        Assert.Equal(JournalEntryType.Reversal, r1.Type);

        var r2 = tx.Reverse(null, null, "devolução total", T.Ctx);
        Assert.Equal(TransactionStatus.Reversed, tx.Status);
        Assert.Contains(new PostingDraft(acc.LedgerAccountId, 150m), r2.Postings);
        Assert.Empty(tx.NetEffect());
        Assert.Equal(ErrorCodes.InvalidStateTransition, Assert.Throws<BusinessRuleException>(() => tx.Reverse(null, null, "de novo", T.Ctx)).Code);
    }

    [Fact]
    [Trait("AC", "AC-010-06")]
    public void AC_010_06_Reversal_cannot_exceed_remaining()
    {
        var (tx, _, _, _) = Expense(amount: 200m);
        Assert.Equal(ErrorCodes.ReversalExceedsRemaining, Assert.Throws<BusinessRuleException>(() => tx.Reverse(T.M(250m), null, "motivo", T.Ctx)).Code);
    }

    [Fact]
    [Trait("AC", "AC-010-07")]
    public void AC_010_07_Transfer_only_total_reversal()
    {
        var (tx, _) = Transaction.CreateTransfer(T.Ws, T.Brl, true, null, null, T.M(100m), T.Account(), T.Account(), null, null, null, T.Ctx);
        Assert.Equal(ErrorCodes.PartialReversalNotAllowed, Assert.Throws<BusinessRuleException>(() => tx.Reverse(T.M(10m), null, "motivo", T.Ctx)).Code);
        tx.Reverse(null, null, "motivo", T.Ctx);
        Assert.Equal(TransactionStatus.Reversed, tx.Status);
    }

    [Fact]
    [Trait("AC", "AC-010-08")]
    public void AC_010_08_Reversal_date_rules()
    {
        var (tx, _) = Transaction.CreateIncomeOrExpense(T.Ws, T.Brl, TransactionType.Expense, true, "x", null, T.M(10m), T.Account(), T.Category(CategoryKind.Expense), null, null, T.Today.AddDays(-5), T.Ctx);
        Assert.Equal(ErrorCodes.InvalidReversalDate, Assert.Throws<ValidationException>(() => tx.Reverse(null, T.Today.AddDays(-6), "motivo", T.Ctx)).Code);
        Assert.Equal(ErrorCodes.DateInFuture, Assert.Throws<ValidationException>(() => tx.Reverse(null, T.Today.AddDays(1), "motivo", T.Ctx)).Code);
        Assert.Equal(ErrorCodes.ReasonRequired, Assert.Throws<ValidationException>(() => tx.Reverse(null, null, "x", T.Ctx)).Code);
    }

    [Fact]
    [Trait("AC", "AC-010-09")]
    public void AC_010_09_Adjustment_reverses_at_original_dates_and_reposts_at_new_ones()
    {
        var acc = T.Account();
        var cat = T.Category(CategoryKind.Expense);
        var (tx, _) = Transaction.CreateIncomeOrExpense(T.Ws, T.Brl, TransactionType.Expense, true, "Luz", null, T.M(200m), acc, cat, null, null, new DateOnly(2026, 12, 5), T.Ctx);
        var drafts = tx.Adjust(T.M(220m), null, null, new DateOnly(2026, 12, 4), null, "valor digitado errado", T.Ctx);
        Assert.Equal(2, drafts.Count);
        Assert.Equal(JournalEntryType.AdjustmentReversal, drafts[0].Type);
        Assert.Equal(new DateOnly(2026, 12, 5), drafts[0].EffectiveDate);
        Assert.Contains(new PostingDraft(acc.LedgerAccountId, 200m), drafts[0].Postings);
        Assert.Equal(JournalEntryType.Adjustment, drafts[1].Type);
        Assert.Equal(new DateOnly(2026, 12, 4), drafts[1].EffectiveDate);
        Assert.Contains(new PostingDraft(acc.LedgerAccountId, -220m), drafts[1].Postings);
        Assert.Equal(220m, tx.Amount);
    }

    [Fact]
    [Trait("AC", "AC-010-10")]
    public void AC_010_10_Adjust_account_moves_effect()
    {
        var a = T.Account();
        var b = T.Account();
        var (tx, _) = Transaction.CreateIncomeOrExpense(T.Ws, T.Brl, TransactionType.Expense, true, "x", null, T.M(50m), a, T.Category(CategoryKind.Expense), null, null, null, T.Ctx);
        var drafts = tx.Adjust(null, b, null, null, null, "conta errada", T.Ctx);
        Assert.Contains(new PostingDraft(a.LedgerAccountId, 50m), drafts[0].Postings);
        Assert.Contains(new PostingDraft(b.LedgerAccountId, -50m), drafts[1].Postings);
        Assert.Equal(b.Id, tx.AccountId);
    }

    [Fact]
    [Trait("AC", "AC-010-11")]
    public void AC_010_11_Adjust_after_partial_reversal_is_not_allowed()
    {
        var (tx, _, _, _) = Expense();
        tx.Reverse(T.M(1m), null, "parcial", T.Ctx);
        Assert.Equal(ErrorCodes.AdjustmentNotAllowed, Assert.Throws<BusinessRuleException>(() => tx.Adjust(T.M(5m), null, null, null, null, "motivo", T.Ctx)).Code);
        Assert.Equal(ErrorCodes.NoChanges, Assert.Throws<BusinessRuleException>(() => Expense().Tx.Adjust(null, null, null, null, null, "motivo", T.Ctx)).Code);
    }

    [Fact]
    [Trait("AC", "AC-010-12")]
    public void AC_010_12_Reclassification_moves_remaining_effect()
    {
        var (tx, _, acc, mercado) = Expense(amount: 200m);
        tx.Reverse(T.M(50m), null, "parcial", T.Ctx);
        var restaurantes = T.Category(CategoryKind.Expense);
        var d = tx.Reclassify(restaurantes, null, T.Ctx);
        Assert.Contains(new PostingDraft(restaurantes.LedgerAccountId, 150m), d.Postings);
        Assert.Contains(new PostingDraft(mercado.LedgerAccountId, -150m), d.Postings);
        Assert.DoesNotContain(d.Postings, p => p.LedgerAccountId == acc.LedgerAccountId);
        Assert.Equal(restaurantes.Id, tx.CategoryId);
    }

    [Fact]
    [Trait("AC", "AC-011-13")]
    public void Stale_version_is_a_concurrency_conflict()
    {
        var (tx, _, _, _) = Expense();
        var ex = Assert.Throws<ConcurrencyConflictException>(() => tx.EnsureVersion(tx.Version + 1));
        Assert.Equal(tx.Version, ex.CurrentVersion);
    }
}
