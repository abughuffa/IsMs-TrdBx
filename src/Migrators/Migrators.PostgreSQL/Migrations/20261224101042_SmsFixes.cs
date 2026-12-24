using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleanArchitecture.Blazor.Migrators.PostgreSQL.Migrations;

/// <inheritdoc />
public partial class _20261224101042_SmsFixes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Inbound messages were stored as Delivered (2); they now have their own status, Received (5).
        migrationBuilder.Sql("UPDATE \"SmsMessages\" SET \"Status\" = 5 WHERE \"Direction\" = 1 AND \"Status\" = 2;");

        migrationBuilder.DropIndex(
            name: "ix_sms_messages_direction_gateway_id",
            table: "SmsMessages");

        migrationBuilder.DropIndex(
            name: "UX_SmsInboundPart_Exact",
            table: "SmsInboundParts");

        migrationBuilder.AlterColumn<string>(
            name: "From",
            table: "SmsMessages",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "Body",
            table: "SmsMessages",
            type: "character varying(4000)",
            maxLength: 4000,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(1600)",
            oldMaxLength: 1600);

        migrationBuilder.AddColumn<int>(
            name: "RetryOfId",
            table: "SmsMessages",
            type: "integer",
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "SmsTemplate",
            table: "SmsConfigTemplates",
            type: "character varying(1600)",
            maxLength: 1600,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(256)",
            oldMaxLength: 256);

        migrationBuilder.CreateIndex(
            name: "ix_sms_messages_created_at",
            table: "SmsMessages",
            column: "created_at");

        migrationBuilder.CreateIndex(
            name: "UX_SmsMessage_InboundGatewayId",
            table: "SmsMessages",
            columns: new[] { "Direction", "GatewayId", "ReceivedAt" },
            unique: true,
            filter: "\"GatewayId\" IS NOT NULL AND \"ReceivedAt\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "UX_SmsMessage_RetryOfId",
            table: "SmsMessages",
            column: "RetryOfId",
            unique: true,
            filter: "\"RetryOfId\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "UX_SmsInboundPart_GatewayId",
            table: "SmsInboundParts",
            columns: new[] { "gateway_id", "ts" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("UPDATE \"SmsMessages\" SET \"Status\" = 2 WHERE \"Direction\" = 1 AND \"Status\" = 5;");
        // Accepted (6) did not exist before; it was stored as Sent (1).
        migrationBuilder.Sql("UPDATE \"SmsMessages\" SET \"Status\" = 1 WHERE \"Status\" = 6;");

        migrationBuilder.DropIndex(
            name: "ix_sms_messages_created_at",
            table: "SmsMessages");

        migrationBuilder.DropIndex(
            name: "UX_SmsMessage_InboundGatewayId",
            table: "SmsMessages");

        migrationBuilder.DropIndex(
            name: "UX_SmsMessage_RetryOfId",
            table: "SmsMessages");

        migrationBuilder.DropIndex(
            name: "UX_SmsInboundPart_GatewayId",
            table: "SmsInboundParts");

        migrationBuilder.DropColumn(
            name: "RetryOfId",
            table: "SmsMessages");

        migrationBuilder.AlterColumn<string>(
            name: "From",
            table: "SmsMessages",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(32)",
            oldMaxLength: 32,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "Body",
            table: "SmsMessages",
            type: "character varying(1600)",
            maxLength: 1600,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(4000)",
            oldMaxLength: 4000);

        migrationBuilder.AlterColumn<string>(
            name: "SmsTemplate",
            table: "SmsConfigTemplates",
            type: "character varying(256)",
            maxLength: 256,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(1600)",
            oldMaxLength: 1600);

        migrationBuilder.CreateIndex(
            name: "ix_sms_messages_direction_gateway_id",
            table: "SmsMessages",
            columns: new[] { "Direction", "GatewayId" },
            unique: true,
            filter: "\"GatewayId\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "UX_SmsInboundPart_Exact",
            table: "SmsInboundParts",
            columns: new[] { "From", "concat_ref", "part_number", "total_parts" },
            unique: true);
    }
}
