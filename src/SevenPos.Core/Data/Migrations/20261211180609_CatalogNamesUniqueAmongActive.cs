using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SevenPos.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class CatalogNamesUniqueAmongActive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_service_lines_name",
                table: "service_lines");

            migrationBuilder.DropIndex(
                name: "ix_products_service_line_id_name",
                table: "products");

            migrationBuilder.CreateIndex(
                name: "ix_service_lines_name",
                table: "service_lines",
                column: "name",
                unique: true,
                filter: "is_active");

            migrationBuilder.CreateIndex(
                name: "ix_products_service_line_id_name",
                table: "products",
                columns: new[] { "service_line_id", "name" },
                unique: true,
                filter: "is_active");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_service_lines_name",
                table: "service_lines");

            migrationBuilder.DropIndex(
                name: "ix_products_service_line_id_name",
                table: "products");

            migrationBuilder.CreateIndex(
                name: "ix_service_lines_name",
                table: "service_lines",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_products_service_line_id_name",
                table: "products",
                columns: new[] { "service_line_id", "name" },
                unique: true);
        }
    }
}
