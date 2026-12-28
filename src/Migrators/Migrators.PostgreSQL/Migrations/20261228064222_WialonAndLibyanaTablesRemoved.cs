using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261228064222_WialonAndLibyanaTablesRemoved : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "LibyanaSimCards");

        migrationBuilder.DropTable(
            name: "WialonUnits");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LibyanaSimCards",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                BExDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                Balance = table.Column<decimal>(type: "numeric(9,3)", precision: 9, scale: 3, nullable: true),
                DExDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                DOExpired = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                DataOffer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                JoinDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                Package = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                SimCardNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                SimCardStatus = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_libyana_sim_cards", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "WialonUnits",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Account = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                Deactivation = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                SimCardNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                StatusOnWialon = table.Column<int>(type: "integer", nullable: true),
                UnitName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                UnitSNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_wialon_units", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_LibyanaSimCard_SimCardNo",
            table: "LibyanaSimCards",
            column: "SimCardNo");

        migrationBuilder.CreateIndex(
            name: "IX_WialonUnit_SimCardNo",
            table: "WialonUnits",
            column: "SimCardNo");

        migrationBuilder.CreateIndex(
            name: "IX_WialonUnit_UnitSNo",
            table: "WialonUnits",
            column: "UnitSNo");
    }
}
