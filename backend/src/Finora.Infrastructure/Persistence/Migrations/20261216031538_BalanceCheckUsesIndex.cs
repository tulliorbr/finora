using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Finora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BalanceCheckUsesIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Filter by workspace_id so ix_postings_workspace_id_journal_entry_id is used (O(1) per row instead of a scan).
            migrationBuilder.Sql("""
                create or replace function finora_check_entry_balanced() returns trigger language plpgsql as $$
                declare s numeric; n int;
                begin
                  select coalesce(sum(amount), 0), count(*) into s, n from postings
                   where workspace_id = new.workspace_id and journal_entry_id = new.journal_entry_id;
                  if n < 2 or s <> 0 then
                    raise exception 'FINORA_UNBALANCED_ENTRY: % (sum=%, n=%)', new.journal_entry_id, s, n using errcode = 'P0002';
                  end if;
                  return null;
                end $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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
                """);
        }
    }
}
