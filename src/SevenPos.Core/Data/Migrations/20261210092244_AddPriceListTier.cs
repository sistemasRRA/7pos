using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SevenPos.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPriceListTier : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "tier",
                table: "price_lists",
                type: "text",
                nullable: false,
                defaultValue: "A");

            // ADR 0016: the client's lists by name; any other list is an A list.
            migrationBuilder.Sql("""
                UPDATE price_lists SET tier = CASE name
                    WHEN 'Lista AA' THEN 'AA' WHEN 'Lista B' THEN 'B' WHEN 'Lista C' THEN 'C' ELSE 'A' END;
                """);
            // AA, B and C now follow list A, so their own prices are no longer read. The 2026 CSV
            // already follows the rule, so nothing a branch sells changes. Down cannot bring them back.
            migrationBuilder.Sql("""
                DELETE FROM price_list_items
                WHERE price_list_id IN (SELECT id FROM price_lists WHERE tier <> 'A');
                """);

            migrationBuilder.CreateIndex(
                name: "ix_price_lists_tier",
                table: "price_lists",
                column: "tier",
                unique: true,
                filter: "is_active");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_price_lists_tier",
                table: "price_lists");

            migrationBuilder.DropColumn(
                name: "tier",
                table: "price_lists");
        }
    }
}
