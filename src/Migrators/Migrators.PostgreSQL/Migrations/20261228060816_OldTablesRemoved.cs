using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261228060816_OldTablesRemoved : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "contacts");

        migrationBuilder.DropTable(
            name: "picklist_sets");

        migrationBuilder.DropTable(
            name: "products");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "contacts",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                created_by_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                last_modified_by_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                country = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                description = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                email = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                last_modified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                phone_number = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_contacts", x => x.id);
                table.ForeignKey(
                    name: "fk_contacts_users_created_by_id",
                    column: x => x.created_by_id,
                    principalTable: "AspNetUsers",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_contacts_users_last_modified_by_id",
                    column: x => x.last_modified_by_id,
                    principalTable: "AspNetUsers",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "picklist_sets",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                created_by_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                description = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                last_modified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                last_modified_by_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                text = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                value = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_picklist_sets", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "products",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                brand = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                created_by_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                description = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                last_modified_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                last_modified_by_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                pictures = table.Column<string>(type: "text", nullable: true),
                price = table.Column<decimal>(type: "numeric", nullable: false),
                unit = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_products", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_contacts_created_by_id",
            table: "contacts",
            column: "created_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_contacts_last_modified_by_id",
            table: "contacts",
            column: "last_modified_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_picklist_sets_name_value",
            table: "picklist_sets",
            columns: new[] { "name", "value" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_products_name",
            table: "products",
            column: "name",
            unique: true);
    }
}
