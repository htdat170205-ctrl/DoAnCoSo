using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehouseDebt.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddReturnRefunds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DebtReductionAmount",
                table: "StockReturns",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "RefundAmount",
                table: "StockReturns",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "RefundStatus",
                table: "StockReturns",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.Sql(
                "UPDATE [StockReturns] SET [RefundStatus] = 'None', [DebtReductionAmount] = [TotalAmount] WHERE [RefundStatus] = '' OR ([RefundStatus] = 'None' AND [DebtReductionAmount] = 0 AND [TotalAmount] > 0);");

            migrationBuilder.AddColumn<decimal>(
                name: "RefundedAmount",
                table: "StockOuts",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "RefundedAmount",
                table: "StockIns",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "ReturnRefundId",
                table: "DebtLedgerEntries",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ReturnRefunds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    TargetType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    StockReturnId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: true),
                    SupplierId = table.Column<int>(type: "int", nullable: true),
                    StockOutId = table.Column<int>(type: "int", nullable: true),
                    StockInId = table.Column<int>(type: "int", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    RefundDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PaymentMethod = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReturnRefunds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReturnRefunds_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnRefunds_StockIns_StockInId",
                        column: x => x.StockInId,
                        principalTable: "StockIns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnRefunds_StockOuts_StockOutId",
                        column: x => x.StockOutId,
                        principalTable: "StockOuts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnRefunds_StockReturns_StockReturnId",
                        column: x => x.StockReturnId,
                        principalTable: "StockReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnRefunds_Suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "Suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnRefunds_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRefunds_Code",
                table: "ReturnRefunds",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRefunds_CustomerId",
                table: "ReturnRefunds",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRefunds_StockInId",
                table: "ReturnRefunds",
                column: "StockInId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRefunds_StockOutId",
                table: "ReturnRefunds",
                column: "StockOutId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRefunds_StockReturnId",
                table: "ReturnRefunds",
                column: "StockReturnId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRefunds_SupplierId",
                table: "ReturnRefunds",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRefunds_UserId",
                table: "ReturnRefunds",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReturnRefunds");

            migrationBuilder.DropColumn(
                name: "DebtReductionAmount",
                table: "StockReturns");

            migrationBuilder.DropColumn(
                name: "RefundAmount",
                table: "StockReturns");

            migrationBuilder.DropColumn(
                name: "RefundStatus",
                table: "StockReturns");

            migrationBuilder.DropColumn(
                name: "RefundedAmount",
                table: "StockOuts");

            migrationBuilder.DropColumn(
                name: "RefundedAmount",
                table: "StockIns");

            migrationBuilder.DropColumn(
                name: "ReturnRefundId",
                table: "DebtLedgerEntries");
        }
    }
}
