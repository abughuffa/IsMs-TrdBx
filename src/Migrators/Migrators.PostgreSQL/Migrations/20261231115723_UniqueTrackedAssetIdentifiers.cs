using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261231115723_UniqueTrackedAssetIdentifiers : Migration
{
    /// <summary>
    /// Removes spaces around the values and turns blank ones into null, which the unique index ignores.
    /// Creating an index fails, and nothing is changed, when two assets still have the same value.
    /// </summary>
    private const string CleanValues = """
        UPDATE "TrackedAssets" SET
            "TrackedAssetCode" = nullif(btrim("TrackedAssetCode", E' \t\r\n\u00A0'), ''),
            "PlateNo" = nullif(btrim("PlateNo", E' \t\r\n\u00A0'), ''),
            "VinSerNo" = nullif(btrim("VinSerNo", E' \t\r\n\u00A0'), '');
        """;

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(CleanValues);

        migrationBuilder.DropIndex(
            name: "IX_TrackedAsset_PlateNo",
            table: "TrackedAssets");

        migrationBuilder.DropIndex(
            name: "IX_TrackedAsset_TrackedAssetCode",
            table: "TrackedAssets");

        migrationBuilder.DropIndex(
            name: "IX_TrackedAsset_VinSerNo",
            table: "TrackedAssets");

        migrationBuilder.CreateIndex(
            name: "IX_TrackedAsset_PlateNo",
            table: "TrackedAssets",
            column: "PlateNo",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TrackedAsset_TrackedAssetCode",
            table: "TrackedAssets",
            column: "TrackedAssetCode",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TrackedAsset_VinSerNo",
            table: "TrackedAssets",
            column: "VinSerNo",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrackedAsset_PlateNo",
            table: "TrackedAssets");

        migrationBuilder.DropIndex(
            name: "IX_TrackedAsset_TrackedAssetCode",
            table: "TrackedAssets");

        migrationBuilder.DropIndex(
            name: "IX_TrackedAsset_VinSerNo",
            table: "TrackedAssets");

        migrationBuilder.CreateIndex(
            name: "IX_TrackedAsset_PlateNo",
            table: "TrackedAssets",
            column: "PlateNo");

        migrationBuilder.CreateIndex(
            name: "IX_TrackedAsset_TrackedAssetCode",
            table: "TrackedAssets",
            column: "TrackedAssetCode");

        migrationBuilder.CreateIndex(
            name: "IX_TrackedAsset_VinSerNo",
            table: "TrackedAssets",
            column: "VinSerNo");
    }
}
