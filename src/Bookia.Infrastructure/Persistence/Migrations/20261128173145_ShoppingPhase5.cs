using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bookia.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class ShoppingPhase5 : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "CouponId",
            table: "Carts",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LastKnownCurrencyCode",
            table: "CartItems",
            type: "nvarchar(3)",
            maxLength: 3,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "LastKnownUnitPrice",
            table: "CartItems",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Carts_CouponId",
            table: "Carts",
            column: "CouponId");

        migrationBuilder.AddCheckConstraint(
            name: "CK_CartItems_QuantityPositive",
            table: "CartItems",
            sql: "[Quantity] > 0");

        migrationBuilder.AddForeignKey(
            name: "FK_Carts_Coupons_CouponId",
            table: "Carts",
            column: "CouponId",
            principalTable: "Coupons",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Carts_Coupons_CouponId",
            table: "Carts");

        migrationBuilder.DropIndex(
            name: "IX_Carts_CouponId",
            table: "Carts");

        migrationBuilder.DropCheckConstraint(
            name: "CK_CartItems_QuantityPositive",
            table: "CartItems");

        migrationBuilder.DropColumn(
            name: "CouponId",
            table: "Carts");

        migrationBuilder.DropColumn(
            name: "LastKnownCurrencyCode",
            table: "CartItems");

        migrationBuilder.DropColumn(
            name: "LastKnownUnitPrice",
            table: "CartItems");
    }
}
