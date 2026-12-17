using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SevenPos.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentCardDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "card_brand",
                table: "payments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "card_type",
                table: "payments",
                type: "text",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_card_details_only_for_cards",
                table: "payments",
                sql: "method = 'Card' OR (card_type IS NULL AND card_brand IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_card_details_only_for_cards",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "card_brand",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "card_type",
                table: "payments");
        }
    }
}
