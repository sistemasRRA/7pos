using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SevenPos.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class PromiseAndKilos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "promised_at_utc",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "max_promise_days",
                table: "service_lines",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            // Client (2026-12-17): 7PLUS takes up to 20 days.
            migrationBuilder.Sql("UPDATE service_lines SET max_promise_days = 20 WHERE upper(name) = '7PLUS';");

            migrationBuilder.AddColumn<int>(
                name: "min_kilos",
                table: "products",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "charged_kilos",
                table: "garments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "weight_kg",
                table: "garments",
                type: "numeric(12,7)",
                precision: 12,
                scale: 7,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "promised_at_utc",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "max_promise_days",
                table: "service_lines");

            migrationBuilder.DropColumn(
                name: "min_kilos",
                table: "products");

            migrationBuilder.DropColumn(
                name: "charged_kilos",
                table: "garments");

            migrationBuilder.DropColumn(
                name: "weight_kg",
                table: "garments");
        }
    }
}
