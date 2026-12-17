using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SevenPos.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class SharedModifiers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_modifiers_modifier_group_id_name",
                table: "modifiers");

            migrationBuilder.DropIndex(
                name: "ix_modifier_groups_service_line_id_name",
                table: "modifier_groups");

            migrationBuilder.CreateTable(
                name: "modifier_service_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    modifier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_modified_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    sync_status = table.Column<string>(type: "text", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_modifier_service_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_modifier_service_lines_modifiers_modifier_id",
                        column: x => x.modifier_id,
                        principalTable: "modifiers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_modifier_service_lines_service_lines_service_line_id",
                        column: x => x.service_line_id,
                        principalTable: "service_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // ADR 0018: merge each service's copies into one shared category and option, before the
            // groups lose their service. Product offers and sold garments move to the kept option;
            // the charge a garment paid is stored on it, so no ticket changes.
            migrationBuilder.Sql("""
                -- One category per name: the copy of the line with the most active categories
                -- (Tintorería), so its step numbers become the shared order. Active copies first.
                CREATE TEMP TABLE group_map AS
                SELECT g.id AS old_id, g.service_line_id,
                       first_value(g.id) OVER (
                           PARTITION BY g.name
                           ORDER BY g.is_active DESC, lc.groups DESC, s.sort_order, g.id) AS new_id
                FROM modifier_groups g
                JOIN service_lines s ON s.id = g.service_line_id
                JOIN (SELECT service_line_id, count(*) FILTER (WHERE is_active) AS groups
                      FROM modifier_groups GROUP BY service_line_id) lc ON lc.service_line_id = g.service_line_id;

                -- One option per category and name: active first, then the kept category's own.
                CREATE TEMP TABLE modifier_map AS
                SELECT m.id AS old_id, gm.new_id AS new_group_id, gm.service_line_id,
                       m.is_active AND g.is_active AS live,
                       first_value(m.id) OVER (
                           PARTITION BY gm.new_id, m.name
                           ORDER BY (m.is_active AND g.is_active) DESC, (m.modifier_group_id = gm.new_id) DESC, m.id) AS new_id
                FROM modifiers m
                JOIN modifier_groups g ON g.id = m.modifier_group_id
                JOIN group_map gm ON gm.old_id = m.modifier_group_id;

                -- "Aplica a": the lines whose copy was active.
                INSERT INTO modifier_service_lines (id, modifier_id, service_line_id, last_modified_utc, sync_status, is_active)
                SELECT gen_random_uuid(), new_id, service_line_id, now(), 'Pending', true
                FROM (SELECT DISTINCT new_id, service_line_id FROM modifier_map WHERE live) applies;

                -- Product offers: one row per product and option, keeping an active one.
                DELETE FROM product_modifiers p
                USING (SELECT pm.id,
                              row_number() OVER (
                                  PARTITION BY pm.product_id, mm.new_id
                                  ORDER BY pm.is_active DESC, (pm.modifier_id = mm.new_id) DESC, pm.id) AS n
                       FROM product_modifiers pm JOIN modifier_map mm ON mm.old_id = pm.modifier_id) ranked
                WHERE p.id = ranked.id AND ranked.n > 1;
                UPDATE product_modifiers p SET modifier_id = mm.new_id
                FROM modifier_map mm WHERE mm.old_id = p.modifier_id AND mm.old_id <> mm.new_id;

                UPDATE garment_modifiers gm SET modifier_id = mm.new_id
                FROM modifier_map mm WHERE mm.old_id = gm.modifier_id AND mm.old_id <> mm.new_id;

                -- The copies go; the kept options move to the kept category.
                DELETE FROM modifiers m USING modifier_map mm WHERE m.id = mm.old_id AND mm.old_id <> mm.new_id;
                UPDATE modifiers m SET modifier_group_id = mm.new_group_id
                FROM modifier_map mm WHERE m.id = mm.new_id AND m.modifier_group_id <> mm.new_group_id;
                DELETE FROM modifier_groups g USING group_map gm WHERE g.id = gm.old_id AND gm.old_id <> gm.new_id;

                -- Options moved in from another line's category go after the category's own.
                UPDATE modifiers m SET sort_order = ranked.n
                FROM (SELECT id, row_number() OVER (PARTITION BY modifier_group_id ORDER BY sort_order, name) AS n FROM modifiers) ranked
                WHERE ranked.id = m.id AND m.sort_order <> ranked.n;

                DROP TABLE modifier_map;
                DROP TABLE group_map;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_modifier_groups_service_lines_service_line_id",
                table: "modifier_groups");

            migrationBuilder.DropColumn(
                name: "service_line_id",
                table: "modifier_groups");

            migrationBuilder.CreateIndex(
                name: "ix_modifiers_modifier_group_id_name",
                table: "modifiers",
                columns: new[] { "modifier_group_id", "name" },
                unique: true,
                filter: "is_active");

            migrationBuilder.CreateIndex(
                name: "ix_modifier_groups_name",
                table: "modifier_groups",
                column: "name",
                unique: true,
                filter: "is_active");

            migrationBuilder.CreateIndex(
                name: "ix_modifier_service_lines_modifier_id_service_line_id",
                table: "modifier_service_lines",
                columns: new[] { "modifier_id", "service_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_modifier_service_lines_service_line_id",
                table: "modifier_service_lines",
                column: "service_line_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The merge can't be undone: going back would need to split each shared option per service again.
            throw new NotSupportedException("SharedModifiers can't be undone: restore a backup taken before it.");
        }
    }
}
