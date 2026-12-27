using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261227095134_AnnualFeePrecision : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<decimal>(
            name: "DailyFees",
            table: "Subscriptions",
            type: "numeric(12,8)",
            precision: 12,
            scale: 8,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "numeric(7,3)",
            oldPrecision: 7,
            oldScale: 3);

        migrationBuilder.AddColumn<bool>(
            name: "EndDateIncluded",
            table: "Subscriptions",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EndDateIncluded",
            table: "Subscriptions");

        migrationBuilder.AlterColumn<decimal>(
            name: "DailyFees",
            table: "Subscriptions",
            type: "numeric(7,3)",
            precision: 7,
            scale: 3,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "numeric(12,8)",
            oldPrecision: 12,
            oldScale: 8);
    }
}
