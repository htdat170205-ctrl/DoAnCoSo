using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehouseDebt.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseOrderRevision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "PurchaseOrders",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Revision",
                table: "PurchaseOrders");
        }
    }
}
