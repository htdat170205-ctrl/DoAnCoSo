using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehouseDebt.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCategoryExpiryAndManufactureDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ManufactureDate",
                table: "StockInDetails",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ManufactureDate",
                table: "InventoryBatches",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequiresExpiryDate",
                table: "Categories",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(@"
                UPDATE Categories
                SET RequiresExpiryDate = 1
                WHERE Name LIKE N'%Thực phẩm%'
                   OR Name LIKE N'%Đồ uống%'
                   OR Name LIKE N'%Nước%'
                   OR Name LIKE N'%Gia vị%';
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ManufactureDate",
                table: "StockInDetails");

            migrationBuilder.DropColumn(
                name: "ManufactureDate",
                table: "InventoryBatches");

            migrationBuilder.DropColumn(
                name: "RequiresExpiryDate",
                table: "Categories");
        }
    }
}
