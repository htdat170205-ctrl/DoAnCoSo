using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehouseDebt.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddVoucherDraftRejectionAndWithdraw : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ProcessedAt",
                table: "VoucherDrafts",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProcessedByUserId",
                table: "VoucherDrafts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "VoucherDrafts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_VoucherDrafts_ProcessedByUserId",
                table: "VoucherDrafts",
                column: "ProcessedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_VoucherDrafts_Users_ProcessedByUserId",
                table: "VoucherDrafts",
                column: "ProcessedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_VoucherDrafts_Users_ProcessedByUserId",
                table: "VoucherDrafts");

            migrationBuilder.DropIndex(
                name: "IX_VoucherDrafts_ProcessedByUserId",
                table: "VoucherDrafts");

            migrationBuilder.DropColumn(
                name: "ProcessedAt",
                table: "VoucherDrafts");

            migrationBuilder.DropColumn(
                name: "ProcessedByUserId",
                table: "VoucherDrafts");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "VoucherDrafts");
        }
    }
}
