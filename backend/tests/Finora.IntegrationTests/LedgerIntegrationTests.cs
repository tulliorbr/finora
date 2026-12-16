using Finora.Application.Accounts;
using Finora.Application.Common;
using Finora.Application.Ledger;
using Finora.Application.Transactions;
using Finora.Domain.Common;
using Finora.Domain.Ledger;
using Finora.Domain.Transactions;
using Finora.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Finora.IntegrationTests;

public class LedgerIntegrationTests(PostgresFixture fixture) : IntegrationTest(fixture)
{
    [Fact]
    [Trait("AC", "AC-007-01")]
    public async Task AC_007_01_Opening_balance_is_posted_against_equity_and_is_not_income()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 1000m);
        Assert.Equal(1000m, await Balance(acc));
        var entries = await App.DbAsync(db => db.JournalEntries.IgnoreQueryFilters().Include(e => e.Postings).Where(e => e.FinancialAccountId == acc).ToListAsync());
        var opening = Assert.Single(entries);
        Assert.Equal(JournalEntryType.Opening, opening.Type);
        Assert.Equal(0m, opening.Postings.Sum(p => p.Amount));
    }

    [Fact]
    [Trait("AC", "AC-009-01")]
    public async Task AC_009_01_Settled_expense_updates_balance_through_a_balanced_entry()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 1000m);
        var mercado = await CategoryId(ana, "Mercado");
        var tx = await Expense(ana, acc, mercado, 200m);
        Assert.Equal(800m, await Balance(acc));
        Assert.Equal(200m, await CategoryNet(mercado));
        var t = await Tx(tx);
        Assert.Equal(TransactionStatus.Settled, t.Status);
        Assert.NotNull(t.SettlementEntryId);
    }

    [Fact]
    [Trait("AC", "AC-011-06")]
    public async Task AC_011_06_Postings_cannot_be_updated_or_deleted()
    {
        var ana = await App.NewWorkspaceAsync();
        await CreateAccount(ana, initial: 10m);
        await using var conn = new NpgsqlConnection(Fixture.ConnectionString);
        await conn.OpenAsync();
        var upd = await Assert.ThrowsAsync<PostgresException>(() => new NpgsqlCommand("update postings set amount = amount * 2", conn).ExecuteNonQueryAsync());
        Assert.Contains("FINORA_APPEND_ONLY", upd.MessageText, StringComparison.Ordinal);
        var del = await Assert.ThrowsAsync<PostgresException>(() => new NpgsqlCommand("delete from journal_entries", conn).ExecuteNonQueryAsync());
        Assert.Contains("FINORA_APPEND_ONLY", del.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "AC-011-07")]
    public async Task AC_011_07_Unbalanced_entry_is_rejected_at_commit()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 10m);
        var ledger = await App.DbAsync(db => db.FinancialAccounts.IgnoreQueryFilters().Where(a => a.Id == acc).Select(a => a.LedgerAccountId).SingleAsync());
        await using var conn = new NpgsqlConnection(Fixture.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var entryId = Guid.CreateVersion7();
        await using (var cmd = new NpgsqlCommand("""
            insert into journal_entries (id, workspace_id, type, effective_date, competence_date, created_at, created_by) values (@e, @w, 'Settlement', '2026-12-01', '2026-12-01', now(), @u);
            insert into postings (id, workspace_id, journal_entry_id, ledger_account_id, amount, currency, effective_date, competence_date) values (@p, @w, @e, @l, 10, 'BRL', '2026-12-01', '2026-12-01');
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("e", entryId);
            cmd.Parameters.AddWithValue("w", ana.WorkspaceId);
            cmd.Parameters.AddWithValue("u", ana.UserId);
            cmd.Parameters.AddWithValue("p", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("l", ledger);
            await cmd.ExecuteNonQueryAsync();
        }

        var ex = await Assert.ThrowsAsync<PostgresException>(() => tx.CommitAsync());
        Assert.Contains("FINORA_UNBALANCED_ENTRY", ex.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "AC-011-08")]
    public async Task AC_011_08_Repeated_request_with_same_key_has_one_effect()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 100m);
        var cat = await CategoryId(ana, "Mercado");
        var key = Key();
        var first = await Expense(ana, acc, cat, 10m, key: key);
        var second = await Expense(ana, acc, cat, 10m, key: key);
        Assert.Equal(first, second);
        Assert.Equal(90m, await Balance(acc));
    }

    [Fact]
    [Trait("AC", "AC-011-09")]
    public async Task AC_011_09_Concurrent_requests_with_same_key_have_one_effect()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 100m);
        var cat = await CategoryId(ana, "Mercado");
        var key = Key();
        var ids = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => Expense(ana, acc, cat, 10m, key: key))));
        Assert.Single(ids.Distinct());
        Assert.Equal(90m, await Balance(acc));
    }

    [Fact]
    [Trait("AC", "AC-011-10")]
    public async Task AC_011_10_Same_key_with_different_input_is_rejected()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 100m);
        var cat = await CategoryId(ana, "Mercado");
        var key = Key();
        await Expense(ana, acc, cat, 10m, key: key);
        var ex = await Assert.ThrowsAsync<IdempotencyKeyReusedException>(() => Expense(ana, acc, cat, 11m, key: key));
        Assert.Equal(ErrorCodes.IdempotencyKeyReused, ex.Code);
        Assert.Equal(90m, await Balance(acc));
    }

    [Fact]
    public async Task Validation_errors_do_not_consume_the_idempotency_key()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 100m);
        var cat = await CategoryId(ana, "Mercado");
        var key = Key();
        await Assert.ThrowsAsync<ValidationException>(() => Expense(ana, acc, cat, 10.001m, key: key));
        await Expense(ana, acc, cat, 10m, key: key);
        Assert.Equal(90m, await Balance(acc));
    }

    [Fact]
    [Trait("AC", "AC-011-11")]
    public async Task AC_011_11_Fifty_concurrent_expenses_keep_balance_exact()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 1000m);
        var cat = await CategoryId(ana, "Mercado");
        await Task.WhenAll(Enumerable.Range(1, 50).Select(i => Task.Run(() => Expense(ana, acc, cat, i * 0.01m))));
        Assert.Equal(1000m - Enumerable.Range(1, 50).Sum(i => i * 0.01m), await Balance(acc));
    }

    [Fact]
    [Trait("AC", "AC-011-12")]
    public async Task AC_011_12_Crossed_concurrent_transfers_do_not_deadlock()
    {
        var ana = await App.NewWorkspaceAsync();
        var a = await CreateAccount(ana, "A", 1000m);
        var b = await CreateAccount(ana, "B", 1000m);
        Task<Guid> Transfer(Guid from, Guid to) => ana.Svc<TransactionService, Guid>(async s =>
            (await s.CreateTransferAsync(new CreateTransferInput(Key(), TransactionStatus.Settled, from, to, 1m, null, null, null, null, null), default)).Id);
        await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Task.Run(() => i % 2 == 0 ? Transfer(a, b) : Transfer(b, a))));
        Assert.Equal(1000m, await Balance(a));
        Assert.Equal(1000m, await Balance(b));
    }

    [Fact]
    [Trait("AC", "AC-011-13")]
    public async Task AC_011_13_Stale_expected_version_is_rejected_without_effect()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 100m);
        var cat = await CategoryId(ana, "Mercado");
        var tx = await Expense(ana, acc, cat, 50m);
        var ex = await Assert.ThrowsAsync<ConcurrencyConflictException>(() => ana.Svc<TransactionService, CommandResult>(s =>
            s.ReverseAsync(new ReverseTransactionInput(Key(), tx, 99, null, null, "motivo"), default)));
        Assert.Equal(1, ex.CurrentVersion);
        Assert.Equal(50m, await Balance(acc));
    }

    [Fact]
    [Trait("AC", "AC-010-02")]
    public async Task AC_010_02_Failure_after_posting_rolls_back_everything()
    {
        var ana = await App.NewWorkspaceAsync();
        var a = await CreateAccount(ana, "A", 500m);
        var b = await CreateAccount(ana, "B", 0m);
        var before = await App.DbAsync(db => db.JournalEntries.IgnoreQueryFilters().CountAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => ana.Run<CommandResult>(async sp =>
        {
            var runner = sp.GetRequiredService<CommandRunner>();
            var tx = sp.GetRequiredService<TransactionService>();
            return await runner.RunAsync("createTransfer", Key(), new { a, b }, async (op, ct) =>
            {
                var from = await tx.LoadAccountRefAsync(a, "a", ct);
                var to = await tx.LoadAccountRefAsync(b, "b", ct);
                var (t, draft) = Transaction.CreateTransfer(ana.WorkspaceId, Domain.Monetary.Currency.BRL, true, null, null, new Domain.Monetary.Money(300m, Domain.Monetary.Currency.BRL), from, to, null, null, null, op);
                sp.GetRequiredService<Application.Abstractions.IFinoraDb>().Transactions.Add(t);
                await tx.PostSettlementAsync(t, draft, op, ct);
                throw new InvalidOperationException("falha injetada após gravar partidas");
            }, CancellationToken.None);
        }));
        Assert.Equal(500m, await Balance(a));
        Assert.Equal(0m, await Balance(b));
        Assert.Equal(before, await App.DbAsync(db => db.JournalEntries.IgnoreQueryFilters().CountAsync()));
        Assert.Equal(0, await App.DbAsync(db => db.Transactions.IgnoreQueryFilters().CountAsync()));
        Assert.Equal(0, await App.DbAsync(db => db.IdempotencyKeys.IgnoreQueryFilters().CountAsync(k => k.Operation == "createTransfer")));
    }

    [Fact]
    [Trait("AC", "AC-010-15")]
    public async Task AC_010_15_Concurrent_partial_reversals_never_exceed_the_amount()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 1000m);
        var cat = await CategoryId(ana, "Mercado");
        var txId = await Expense(ana, acc, cat, 100m);

        async Task<bool> TryReverse()
        {
            for (var attempt = 0; attempt < 30; attempt++)
            {
                var version = (await Tx(txId)).Version;
                try
                {
                    await ana.Svc<TransactionService, CommandResult>(s => s.ReverseAsync(new ReverseTransactionInput(Key(), txId, version, 10m, null, "estorno parcial"), default));
                    return true;
                }
                catch (ConcurrencyConflictException)
                {
                }
                catch (BusinessRuleException)
                {
                    return false;
                }
            }

            return false;
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(TryReverse)));
        var t = await Tx(txId);
        Assert.Equal(10, results.Count(r => r));
        Assert.Equal(100m, t.ReversedAmount);
        Assert.Equal(TransactionStatus.Reversed, t.Status);
        Assert.Equal(1000m, await Balance(acc));
    }

    [Fact]
    [Trait("AC", "AC-011-16")]
    public async Task AC_011_16_Reconciliation_reports_induced_divergence()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 100m);
        await using (var conn = new NpgsqlConnection(Fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await new NpgsqlCommand("update account_balances set balance = balance + 0.01 where balance = 100", conn).ExecuteNonQueryAsync();
        }

        var divergences = await ana.Svc<Reconciler, IReadOnlyList<ReconciliationDivergence>>(r => r.CheckAsync(ana.WorkspaceId, default));
        var d = Assert.Single(divergences);
        Assert.Equal(100.01m, d.Stored);
        Assert.Equal(100m, d.FromPostings);

        // Restore so the end-of-test reconciliation passes.
        await using (var conn = new NpgsqlConnection(Fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await new NpgsqlCommand("update account_balances set balance = 100 where balance = 100.01", conn).ExecuteNonQueryAsync();
        }

        _ = acc;
    }

    [Fact]
    [Trait("AC", "AC-011-17")]
    public async Task AC_011_17_Each_mutation_writes_one_audit_event_with_correlation()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 100m);
        var events = await App.DbAsync(db => db.AuditEvents.IgnoreQueryFilters().Where(e => e.EntityId == acc).ToListAsync());
        var e = Assert.Single(events);
        Assert.Equal("createAccount", e.Operation);
        Assert.StartsWith("test-", e.CorrelationId, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "AC-016-03")]
    public async Task Resources_of_another_workspace_are_not_found()
    {
        var ana = await App.NewWorkspaceAsync("Ana");
        var bia = await App.NewWorkspaceAsync("Bia");
        var anaAcc = await CreateAccount(ana, initial: 100m);
        var biaCat = await CategoryId(bia, "Mercado");
        var anaCat = await CategoryId(ana, "Mercado");
        await Assert.ThrowsAsync<NotFoundException>(() => Expense(bia, anaAcc, biaCat, 1m));
        await Assert.ThrowsAsync<NotFoundException>(() => Expense(ana, anaAcc, biaCat, 1m));
        var anaTx = await Expense(ana, anaAcc, anaCat, 1m);
        await Assert.ThrowsAsync<NotFoundException>(() => bia.Svc<TransactionService, CommandResult>(s => s.ReverseAsync(new ReverseTransactionInput(Key(), anaTx, 1, null, null, "motivo"), default)));
        Assert.Equal(99m, await Balance(anaAcc));
    }

    [Fact]
    [Trait("AC", "AC-016-04")]
    public async Task Viewer_cannot_write_and_editor_cannot_manage_accounts()
    {
        var ana = await App.NewWorkspaceAsync();
        var acc = await CreateAccount(ana, initial: 100m);
        var cat = await CategoryId(ana, "Mercado");
        var viewer = await App.AddMemberAsync(ana, Domain.Workspaces.WorkspaceRole.Viewer);
        var editor = await App.AddMemberAsync(ana, Domain.Workspaces.WorkspaceRole.Editor, "Edu");
        await Assert.ThrowsAsync<ForbiddenException>(() => Expense(viewer, acc, cat, 1m));
        await Assert.ThrowsAsync<ForbiddenException>(() => CreateAccount(editor, "Outra"));
        await Expense(editor, acc, cat, 1m);
        Assert.Equal(99m, await Balance(acc));
    }

    [Fact]
    [Trait("AC", "AC-007-04")]
    public async Task Account_name_must_be_unique_among_active_accounts()
    {
        var ana = await App.NewWorkspaceAsync();
        await CreateAccount(ana, "Conta Corrente");
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateAccount(ana, "conta  CORRENTE"));
        Assert.Equal(ErrorCodes.AccountNameTaken, ex.Code);
    }

    [Fact]
    [Trait("AC", "AC-007-06")]
    public async Task AC_007_06_Archive_racing_with_expense_never_leaves_archived_account_with_balance()
    {
        var ana = await App.NewWorkspaceAsync();
        var cat = await CategoryId(ana, "Mercado");
        for (var i = 0; i < 5; i++)
        {
            var acc = await CreateAccount(ana, $"Conta {i}", 0m);
            var archive = Task.Run(async () =>
            {
                try
                {
                    await ana.Svc<AccountService, CommandResult>(s => s.ArchiveAsync(acc, 1, default));
                }
                catch (DomainException)
                {
                }
            });
            var expense = Task.Run(async () =>
            {
                try
                {
                    await Expense(ana, acc, cat, 5m);
                }
                catch (DomainException)
                {
                }
            });
            await Task.WhenAll(archive, expense);
            var state = await App.DbAsync(db => db.FinancialAccounts.IgnoreQueryFilters().SingleAsync(a => a.Id == acc));
            var balance = await Balance(acc);
            Assert.False(!state.IsActive && balance != 0m);
        }
    }
}
