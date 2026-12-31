using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261231192034_LoginAudits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "login_audits",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                login_time_utc = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                user_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                user_name = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                ip_address = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                browser_info = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true),
                provider = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                success = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_login_audits", x => x.id);
                table.ForeignKey(
                    name: "fk_login_audits_users_user_id",
                    column: x => x.user_id,
                    principalTable: "AspNetUsers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "ix_login_audits_login_time_utc",
            table: "login_audits",
            column: "login_time_utc");

        migrationBuilder.CreateIndex(
            name: "ix_login_audits_user_id",
            table: "login_audits",
            column: "user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "login_audits");
    }
}
