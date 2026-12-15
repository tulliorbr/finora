using Finora.Domain.Categories;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Transactions;
using FsCheck;
using FsCheck.Fluent;

namespace Finora.Domain.Tests;

/// <summary>
/// AC-010-13/14, AC-011-05 (domain part): random sequences of corrections keep every entry balanced and the
/// accumulated postings equal to the net effect computed from state (INV-010-A, INV-06, INV-07).
/// </summary>
public class LedgerPropertyTests
{
    private enum Op
    {
        PartialReverse,
        TotalReverse,
        Reclassify,
        AdjustAmount,
        AdjustAccount,
    }

    private static readonly Gen<(int Kind, int Cents, (Op Op, int Pct)[] Ops)> Scenario =
        from kind in Gen.Choose(0, 2)
        from cents in Gen.Choose(1, 50_000_000)
        from ops in Gen.ArrayOf(Gen.Elements(Op.PartialReverse, Op.TotalReverse, Op.Reclassify, Op.AdjustAmount, Op.AdjustAccount).Zip(Gen.Choose(1, 100)))
        select (kind, cents, ops);

    [Fact]
    [Trait("AC", "AC-010-13")]
    public void AC_010_13_Postings_always_equal_state_net_effect()
    {
        Props.ForAll(Scenario, s =>
        {
            var type = (TransactionType)s.Kind;
            var acc = T.Account();
            var (tx, first) = type == TransactionType.Transfer
                ? Transaction.CreateTransfer(T.Ws, T.Brl, true, null, null, T.M(s.Cents / 100m), acc, T.Account(), null, null, T.Today.AddDays(-30), T.Ctx)
                : Transaction.CreateIncomeOrExpense(T.Ws, T.Brl, type, true, "x", null, T.M(s.Cents / 100m), acc, T.Category(type == TransactionType.Income ? CategoryKind.Income : CategoryKind.Expense), null, null, T.Today.AddDays(-30), T.Ctx);
            var ledger = new Dictionary<Guid, decimal>();
            Apply(ledger, first!);

            foreach (var (op, pct) in s.Ops)
            {
                try
                {
                    var drafts = op switch
                    {
                        Op.PartialReverse => [tx.Reverse(T.M(Math.Max(0.01m, decimal.Round(tx.RemainingAmount * pct / 100m, 2))), null, "motivo", T.Ctx)],
                        Op.TotalReverse => [tx.Reverse(null, null, "motivo", T.Ctx)],
                        Op.Reclassify => [tx.Reclassify(T.Category(type == TransactionType.Income ? CategoryKind.Income : CategoryKind.Expense), null, T.Ctx)],
                        Op.AdjustAmount => tx.Adjust(T.M(pct * 3.17m), null, null, null, null, "motivo", T.Ctx),
                        _ => tx.Adjust(null, T.Account(), null, null, null, "motivo", T.Ctx),
                    };
                    foreach (var d in drafts)
                    {
                        Apply(ledger, d);
                    }
                }
                catch (DomainException)
                {
                    // Rejected operations must have no effect (checked below by the invariant).
                }

                // INV-07
                Assert.InRange(tx.ReversedAmount, 0m, tx.Amount);

                // INV-010-A: postings accumulated == net effect from state; every other account nets to zero.
                var expected = tx.NetEffect().ToDictionary(p => p.LedgerAccountId, p => p.Amount);
                foreach (var (ledgerId, balance) in ledger)
                {
                    Assert.Equal(expected.GetValueOrDefault(ledgerId), balance);
                }

                Assert.Equal(0m, ledger.Values.Sum()); // INV-12 for the transaction
            }
        });
    }

    [Fact]
    [Trait("AC", "AC-010-14")]
    public void AC_010_14_Total_reversal_restores_all_balances_to_zero()
    {
        var gen = from cents in Gen.Choose(1, 99_999_999) from partials in Gen.ListOf(Gen.Choose(1, 99)) select (cents, partials);
        Props.ForAll(gen, s =>
        {
            var (tx, first) = Transaction.CreateIncomeOrExpense(T.Ws, T.Brl, TransactionType.Expense, true, "x", null, T.M(s.cents / 100m), T.Account(), T.Category(CategoryKind.Expense), null, null, null, T.Ctx);
            var ledger = new Dictionary<Guid, decimal>();
            Apply(ledger, first!);
            foreach (var p in s.partials)
            {
                var amount = decimal.Round(tx.RemainingAmount * p / 100m, 2);
                if (amount >= 0.01m && amount < tx.RemainingAmount)
                {
                    Apply(ledger, tx.Reverse(T.M(amount), null, "parcial", T.Ctx));
                }
            }

            Apply(ledger, tx.Reverse(null, null, "total", T.Ctx));
            Assert.All(ledger.Values, v => Assert.Equal(0m, v));
            Assert.Equal(TransactionStatus.Reversed, tx.Status);
        });
    }

    private static void Apply(Dictionary<Guid, decimal> ledger, JournalEntryDraft draft)
    {
        draft.EnsureBalanced(); // INV-01/02
        foreach (var p in draft.Postings)
        {
            ledger[p.LedgerAccountId] = ledger.GetValueOrDefault(p.LedgerAccountId) + p.Amount;
        }
    }
}
