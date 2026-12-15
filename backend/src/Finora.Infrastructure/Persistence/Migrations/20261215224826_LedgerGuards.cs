using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Finora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LedgerGuards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // INV-04: append-only tables (SPEC-006 §3).
            migrationBuilder.Sql("""
                create or replace function finora_forbid_mutation() returns trigger language plpgsql as $$
                begin
                  raise exception 'FINORA_APPEND_ONLY: % is append-only', tg_table_name using errcode = 'P0001';
                end $$;

                create trigger journal_entries_append_only before update or delete on journal_entries
                  for each row execute function finora_forbid_mutation();
                create trigger postings_append_only before update or delete on postings
                  for each row execute function finora_forbid_mutation();
                create trigger audit_events_append_only before update or delete on audit_events
                  for each row execute function finora_forbid_mutation();
                """);

            // INV-01: every journal entry has >= 2 postings summing to zero, checked at commit.
            migrationBuilder.Sql("""
                create or replace function finora_check_entry_balanced() returns trigger language plpgsql as $$
                declare s numeric; n int;
                begin
                  select coalesce(sum(amount), 0), count(*) into s, n from postings where journal_entry_id = new.journal_entry_id;
                  if n < 2 or s <> 0 then
                    raise exception 'FINORA_UNBALANCED_ENTRY: % (sum=%, n=%)', new.journal_entry_id, s, n using errcode = 'P0002';
                  end if;
                  return null;
                end $$;

                create constraint trigger postings_balanced after insert on postings
                  deferrable initially deferred
                  for each row execute function finora_check_entry_balanced();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                drop trigger if exists postings_balanced on postings;
                drop trigger if exists journal_entries_append_only on journal_entries;
                drop trigger if exists postings_append_only on postings;
                drop trigger if exists audit_events_append_only on audit_events;
                drop function if exists finora_check_entry_balanced();
                drop function if exists finora_forbid_mutation();
                """);
        }
    }
}
