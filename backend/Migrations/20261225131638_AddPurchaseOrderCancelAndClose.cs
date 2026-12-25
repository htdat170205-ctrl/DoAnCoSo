using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehouseDebt.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseOrderCancelAndClose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "StatusChangedAt",
                table: "PurchaseOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StatusChangedByUserId",
                table: "PurchaseOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusReason",
                table: "PurchaseOrders",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_StatusChangedByUserId",
                table: "PurchaseOrders",
                column: "StatusChangedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseOrders_Users_StatusChangedByUserId",
                table: "PurchaseOrders",
                column: "StatusChangedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseOrders_Users_StatusChangedByUserId",
                table: "PurchaseOrders");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseOrders_StatusChangedByUserId",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "StatusChangedAt",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "StatusChangedByUserId",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "StatusReason",
                table: "PurchaseOrders");
        }
    }
}
