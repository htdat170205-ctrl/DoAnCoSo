using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehouseDebt.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddStockAdjustmentApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "StockAdjustments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ApprovedByUserId",
                table: "StockAdjustments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RejectedAt",
                table: "StockAdjustments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RejectedByUserId",
                table: "StockAdjustments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "StockAdjustments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "StockAdjustments",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Approved");

            migrationBuilder.CreateIndex(
                name: "IX_StockAdjustments_ApprovedByUserId",
                table: "StockAdjustments",
                column: "ApprovedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_StockAdjustments_RejectedByUserId",
                table: "StockAdjustments",
                column: "RejectedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_StockAdjustments_Users_ApprovedByUserId",
                table: "StockAdjustments",
                column: "ApprovedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StockAdjustments_Users_RejectedByUserId",
                table: "StockAdjustments",
                column: "RejectedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                "UPDATE StockAdjustments SET ApprovedByUserId = UserId, ApprovedAt = CreatedAt WHERE Status = 'Approved' AND ApprovedAt IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StockAdjustments_Users_ApprovedByUserId",
                table: "StockAdjustments");

            migrationBuilder.DropForeignKey(
                name: "FK_StockAdjustments_Users_RejectedByUserId",
                table: "StockAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_StockAdjustments_ApprovedByUserId",
                table: "StockAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_StockAdjustments_RejectedByUserId",
                table: "StockAdjustments");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "StockAdjustments");

            migrationBuilder.DropColumn(
                name: "ApprovedByUserId",
                table: "StockAdjustments");

            migrationBuilder.DropColumn(
                name: "RejectedAt",
                table: "StockAdjustments");

            migrationBuilder.DropColumn(
                name: "RejectedByUserId",
                table: "StockAdjustments");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "StockAdjustments");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "StockAdjustments");
        }
    }
}
