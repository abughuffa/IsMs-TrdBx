using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261231120618_UniqueUnitAndSimCardNumbers : Migration
{
    /// <summary>
    /// Removes spaces around the numbers. Creating an index fails, and nothing is changed, when two
    /// units or two SIM cards still have the same number.
    /// </summary>
    private static string Trim(string table, string column) => $$"""
        UPDATE "{{table}}" SET "{{column}}" = btrim("{{column}}", E' \t\r\n\u00A0')
        WHERE "{{column}}" <> btrim("{{column}}", E' \t\r\n\u00A0');
        """;

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Trim("TrackingUnits", "SNo"));
        migrationBuilder.Sql(Trim("SimCards", "SimCardNo"));

        migrationBuilder.DropIndex(
            name: "IX_TrackingUnit_SNo",
            table: "TrackingUnits");

        migrationBuilder.DropIndex(
            name: "IX_SimCard_SimCardNo",
            table: "SimCards");

        migrationBuilder.CreateIndex(
            name: "IX_TrackingUnit_SNo",
            table: "TrackingUnits",
            column: "SNo",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SimCard_SimCardNo",
            table: "SimCards",
            column: "SimCardNo",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrackingUnit_SNo",
            table: "TrackingUnits");

        migrationBuilder.DropIndex(
            name: "IX_SimCard_SimCardNo",
            table: "SimCards");

        migrationBuilder.CreateIndex(
            name: "IX_TrackingUnit_SNo",
            table: "TrackingUnits",
            column: "SNo");

        migrationBuilder.CreateIndex(
            name: "IX_SimCard_SimCardNo",
            table: "SimCards",
            column: "SimCardNo");
    }
}
