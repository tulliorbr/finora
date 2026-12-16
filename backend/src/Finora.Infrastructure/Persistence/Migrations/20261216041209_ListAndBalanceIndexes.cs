using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Finora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListAndBalanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Default transaction listing (SPEC-009 §7): ORDER BY coalesce(settlement_date, due_date) DESC, seq DESC.
            // Expression index lets the keyset page read 26 rows instead of sorting the workspace (NFR-PERF-01).
            migrationBuilder.Sql("""
                create index ix_transactions_workspace_list_date
                  on transactions (workspace_id, (coalesce(settlement_date, due_date)) desc, seq desc);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop index if exists ix_transactions_workspace_list_date;");
        }
    }
}
