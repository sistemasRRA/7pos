using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SevenPos.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTicketDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "delivered_at_utc",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "delivered_by_user_id",
                table: "tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "received_by",
                table: "tickets",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_tickets_delivered_by_user_id",
                table: "tickets",
                column: "delivered_by_user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_tickets_users_delivered_by_user_id",
                table: "tickets",
                column: "delivered_by_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Open tickets now follow their garments (docs/features/garment-control.md, rule 8). Garments moved in
            // Control prendas before this migration left their ticket behind, so set it once here.
            migrationBuilder.Sql("""
                UPDATE tickets t SET status = CASE
                    WHEN NOT EXISTS (SELECT 1 FROM garments g WHERE g.ticket_id = t.id AND g.is_active AND g.status <> 'Dirty') THEN 'Received'
                    WHEN NOT EXISTS (SELECT 1 FROM garments g WHERE g.ticket_id = t.id AND g.is_active AND g.status <> 'Assembled') THEN 'Ready'
                    ELSE 'InProcess' END
                WHERE t.status IN ('Received', 'InProcess', 'Ready');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_tickets_users_delivered_by_user_id",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "ix_tickets_delivered_by_user_id",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "delivered_at_utc",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "delivered_by_user_id",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "received_by",
                table: "tickets");
        }
    }
}
