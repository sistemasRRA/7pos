using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SevenPos.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class BranchServicesAndContact : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "address",
                table: "branches",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "email",
                table: "branches",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "phone",
                table: "branches",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "branch_service_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_modified_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    sync_status = table.Column<string>(type: "text", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_branch_service_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_branch_service_lines_branches_branch_id",
                        column: x => x.branch_id,
                        principalTable: "branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_branch_service_lines_price_lists_price_list_id",
                        column: x => x.price_list_id,
                        principalTable: "price_lists",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_branch_service_lines_service_lines_service_line_id",
                        column: x => x.service_line_id,
                        principalTable: "service_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_branch_service_lines_branch_id_service_line_id",
                table: "branch_service_lines",
                columns: new[] { "branch_id", "service_line_id" },
                unique: true,
                filter: "is_active");

            migrationBuilder.CreateIndex(
                name: "ix_branch_service_lines_price_list_id",
                table: "branch_service_lines",
                column: "price_list_id");

            migrationBuilder.CreateIndex(
                name: "ix_branch_service_lines_service_line_id",
                table: "branch_service_lines",
                column: "service_line_id");

            // ADR 0020: each branch keeps selling every active service from the list it had. A branch without a list
            // gets no services, so it still sells nothing. Only then is the old column dropped.
            migrationBuilder.Sql("""
                INSERT INTO branch_service_lines (id, branch_id, service_line_id, price_list_id, last_modified_utc, sync_status, is_active)
                SELECT gen_random_uuid(), b.id, l.id, b.price_list_id, now(), 'Pending', true
                FROM branches b CROSS JOIN service_lines l
                WHERE b.price_list_id IS NOT NULL AND l.is_active;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_branches_price_lists_price_list_id",
                table: "branches");

            migrationBuilder.DropIndex(
                name: "ix_branches_price_list_id",
                table: "branches");

            migrationBuilder.DropColumn(
                name: "price_list_id",
                table: "branches");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "address",
                table: "branches");

            migrationBuilder.DropColumn(
                name: "email",
                table: "branches");

            migrationBuilder.DropColumn(
                name: "phone",
                table: "branches");

            migrationBuilder.AddColumn<Guid>(
                name: "price_list_id",
                table: "branches",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_branches_price_list_id",
                table: "branches",
                column: "price_list_id");

            migrationBuilder.AddForeignKey(
                name: "fk_branches_price_lists_price_list_id",
                table: "branches",
                column: "price_list_id",
                principalTable: "price_lists",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Back to one list per branch: the list of its first active service, by service order.
            migrationBuilder.Sql("""
                UPDATE branches b SET price_list_id = (
                    SELECT s.price_list_id FROM branch_service_lines s JOIN service_lines l ON l.id = s.service_line_id
                    WHERE s.branch_id = b.id AND s.is_active ORDER BY l.sort_order, l.name LIMIT 1);
                """);

            migrationBuilder.DropTable(
                name: "branch_service_lines");

        }
    }
}
