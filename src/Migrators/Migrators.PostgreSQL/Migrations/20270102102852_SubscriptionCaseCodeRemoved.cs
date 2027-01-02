using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20270102102852_SubscriptionCaseCodeRemoved : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CaseCode",
            table: "Subscriptions");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "CaseCode",
            table: "Subscriptions",
            type: "integer",
            nullable: false,
            defaultValue: 0);
    }
}
