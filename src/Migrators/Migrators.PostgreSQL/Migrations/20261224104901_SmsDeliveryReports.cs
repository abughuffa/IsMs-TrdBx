using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261224104901_SmsDeliveryReports : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_SmsMessage_Reference",
            table: "SmsMessages",
            column: "Reference",
            filter: "\"Reference\" IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_SmsMessage_Reference",
            table: "SmsMessages");
    }
}
