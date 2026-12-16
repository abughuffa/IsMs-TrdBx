using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261216121150_WialonAccessRights : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WialonAccessPresets",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                item_kind = table.Column<int>(type: "integer", nullable: false),
                access_mask = table.Column<long>(type: "bigint", nullable: true),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                created_by_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                last_modified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                last_modified_by_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wialon_access_presets", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "WialonAccessRules",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                billing_plan = table.Column<int>(type: "integer", nullable: false),
                holder = table.Column<int>(type: "integer", nullable: false),
                target = table.Column<int>(type: "integer", nullable: false),
                preset_id = table.Column<int>(type: "integer", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                created_by_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                last_modified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                last_modified_by_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wialon_access_rules", x => x.id);
                table.ForeignKey(
                    name: "fk_wialon_access_rules_wialon_access_presets_preset_id",
                    column: x => x.preset_id,
                    principalTable: "WialonAccessPresets",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "ix_wialon_access_presets_item_kind_name",
            table: "WialonAccessPresets",
            columns: new[] { "item_kind", "name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_wialon_access_rules_billing_plan_holder_target",
            table: "WialonAccessRules",
            columns: new[] { "billing_plan", "holder", "target" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_wialon_access_rules_preset_id",
            table: "WialonAccessRules",
            column: "preset_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WialonAccessRules");

        migrationBuilder.DropTable(
            name: "WialonAccessPresets");
    }
}
