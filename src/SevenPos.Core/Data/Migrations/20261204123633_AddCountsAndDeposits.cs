using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SevenPos.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCountsAndDeposits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "blind_cash_count",
                table: "shifts",
                newName: "counted_cash");

            migrationBuilder.AddColumn<string>(
                name: "card_count",
                table: "shifts",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "card_counted_at_utc",
                table: "shifts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "card_difference",
                table: "shifts",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cash_count",
                table: "shifts",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "cash_counted_at_utc",
                table: "shifts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "counted_card",
                table: "shifts",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "deposits",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    observations = table.Column<string>(type: "text", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_modified_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    sync_status = table.Column<string>(type: "text", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    bills = table.Column<string>(type: "jsonb", nullable: true),
                    cards = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deposits", x => x.id);
                    table.CheckConstraint("ck_deposits_amount_positive", "amount > 0");
                    table.ForeignKey(
                        name: "fk_deposits_shifts_shift_id",
                        column: x => x.shift_id,
                        principalTable: "shifts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deposits_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_deposits_shift_id",
                table: "deposits",
                column: "shift_id");

            migrationBuilder.CreateIndex(
                name: "ix_deposits_user_id",
                table: "deposits",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "deposits");

            migrationBuilder.DropColumn(
                name: "card_count",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "card_counted_at_utc",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "card_difference",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "cash_count",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "cash_counted_at_utc",
                table: "shifts");

            migrationBuilder.DropColumn(
                name: "counted_card",
                table: "shifts");

            migrationBuilder.RenameColumn(
                name: "counted_cash",
                table: "shifts",
                newName: "blind_cash_count");
        }
    }
}
