using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SevenPos.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentCashReceived : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "cash_received",
                table: "payments",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "received_bills",
                table: "payments",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_cash_received_only_for_cash",
                table: "payments",
                sql: "cash_received IS NULL OR (method = 'Cash' AND cash_received >= amount)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_cash_received_only_for_cash",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "cash_received",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "received_bills",
                table: "payments");
        }
    }
}
