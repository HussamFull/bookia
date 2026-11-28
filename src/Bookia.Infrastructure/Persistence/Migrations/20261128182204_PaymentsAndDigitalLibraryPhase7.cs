using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bookia.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class PaymentsAndDigitalLibraryPhase7 : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Refunds_PaymentId",
            table: "Refunds");

        migrationBuilder.DropIndex(
            name: "IX_Payments_IdempotencyKey",
            table: "Payments");

        migrationBuilder.DropIndex(
            name: "IX_Payments_OrderId",
            table: "Payments");

        migrationBuilder.AddColumn<string>(
            name: "IdempotencyKey",
            table: "Refunds",
            type: "nvarchar(128)",
            maxLength: 128,
            nullable: false,
            defaultValue: "");
        migrationBuilder.Sql(
            "UPDATE [Refunds] SET [IdempotencyKey] = CONVERT(nvarchar(36), NEWID()) WHERE [IdempotencyKey] = N'';");

        migrationBuilder.CreateIndex(
            name: "IX_Refunds_PaymentId_IdempotencyKey",
            table: "Refunds",
            columns: new[] { "PaymentId", "IdempotencyKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Payments_OrderId_IdempotencyKey",
            table: "Payments",
            columns: new[] { "OrderId", "IdempotencyKey" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Refunds_PaymentId_IdempotencyKey",
            table: "Refunds");

        migrationBuilder.DropIndex(
            name: "IX_Payments_OrderId_IdempotencyKey",
            table: "Payments");

        migrationBuilder.DropColumn(
            name: "IdempotencyKey",
            table: "Refunds");

        migrationBuilder.CreateIndex(
            name: "IX_Refunds_PaymentId",
            table: "Refunds",
            column: "PaymentId");

        migrationBuilder.CreateIndex(
            name: "IX_Payments_IdempotencyKey",
            table: "Payments",
            column: "IdempotencyKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Payments_OrderId",
            table: "Payments",
            column: "OrderId");
    }
}
