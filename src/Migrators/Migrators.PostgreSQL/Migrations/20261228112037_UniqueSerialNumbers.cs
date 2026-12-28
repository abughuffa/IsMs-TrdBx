using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261228112037_UniqueSerialNumbers : Migration
{
    /// <summary>
    /// Renumbers repeated yyyyMM-NNN numbers so the unique index can be created. The oldest record
    /// keeps its number; the others get the next free numbers of the same month, oldest first.
    /// </summary>
    private static string RenumberDuplicates(string table, string column) => $$"""
        WITH ranked AS (
            SELECT id, "{{column}}" AS no, left("{{column}}", 7) AS prefix,
                   row_number() OVER (PARTITION BY "{{column}}" ORDER BY id) AS copy
            FROM "{{table}}"
            WHERE "{{column}}" ~ '^[0-9]{6}-[0-9]{1,9}$'
        ), last AS (
            SELECT prefix, max(substr(no, 8)::int) AS seq FROM ranked GROUP BY prefix
        ), renumbered AS (
            SELECT r.id, r.prefix, l.seq + row_number() OVER (PARTITION BY r.prefix ORDER BY r.id) AS seq
            FROM ranked r JOIN last l USING (prefix)
            WHERE r.copy > 1
        )
        UPDATE "{{table}}" t
        SET "{{column}}" = n.prefix || lpad(n.seq::text, greatest(3, length(n.seq::text)), '0')
        FROM renumbered n
        WHERE t.id = n.id;
        """;

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(RenumberDuplicates("Tickets", "TicketNo"));
        migrationBuilder.Sql(RenumberDuplicates("ServiceLogs", "ServiceNo"));
        migrationBuilder.Sql(RenumberDuplicates("Invoices", "InvoiceNo"));
        migrationBuilder.Sql(RenumberDuplicates("TrackedAssets", "TrackedAssetNo"));

        migrationBuilder.DropIndex(
            name: "IX_TrackedAsset_TrackedAssetNo",
            table: "TrackedAssets");

        migrationBuilder.DropIndex(
            name: "IX_Ticket_TicketNo",
            table: "Tickets");

        migrationBuilder.DropIndex(
            name: "IX_ServiceLog_ServiceNo",
            table: "ServiceLogs");

        migrationBuilder.DropIndex(
            name: "IX_Invoice_InvoiceNo",
            table: "Invoices");

        migrationBuilder.CreateIndex(
            name: "IX_TrackedAsset_TrackedAssetNo",
            table: "TrackedAssets",
            column: "TrackedAssetNo",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Ticket_TicketNo",
            table: "Tickets",
            column: "TicketNo",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ServiceLog_ServiceNo",
            table: "ServiceLogs",
            column: "ServiceNo",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Invoice_InvoiceNo",
            table: "Invoices",
            column: "InvoiceNo",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TrackedAsset_TrackedAssetNo",
            table: "TrackedAssets");

        migrationBuilder.DropIndex(
            name: "IX_Ticket_TicketNo",
            table: "Tickets");

        migrationBuilder.DropIndex(
            name: "IX_ServiceLog_ServiceNo",
            table: "ServiceLogs");

        migrationBuilder.DropIndex(
            name: "IX_Invoice_InvoiceNo",
            table: "Invoices");

        migrationBuilder.CreateIndex(
            name: "IX_TrackedAsset_TrackedAssetNo",
            table: "TrackedAssets",
            column: "TrackedAssetNo");

        migrationBuilder.CreateIndex(
            name: "IX_Ticket_TicketNo",
            table: "Tickets",
            column: "TicketNo");

        migrationBuilder.CreateIndex(
            name: "IX_ServiceLog_ServiceNo",
            table: "ServiceLogs",
            column: "ServiceNo");

        migrationBuilder.CreateIndex(
            name: "IX_Invoice_InvoiceNo",
            table: "Invoices",
            column: "InvoiceNo");
    }
}
