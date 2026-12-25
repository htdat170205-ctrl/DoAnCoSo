using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WarehouseDebt.Api.Controllers;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Tests;

public class ReturnRefundTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public ReturnRefundTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        _db.Users.AddRange(
            new User { Username = "admin", PasswordHash = "h", FullName = "Admin", Role = UserRoles.Admin },
            new User { Username = "thukho", PasswordHash = "h", FullName = "Thủ kho", Role = UserRoles.Warehouse },
            new User { Username = "ketoan", PasswordHash = "h", FullName = "Kế toán", Role = UserRoles.Accountant }
        );
        _db.Warehouses.Add(new Warehouse { Code = "KHO-1", Name = "Kho 1" });
        _db.Categories.Add(new Category { Name = "Cat" });
        _db.Units.Add(new Unit { Name = "Thùng", Symbol = "thùng" });
        _db.Suppliers.Add(new Supplier { Code = "NCC1", Name = "NCC A", DebtLimit = 100000000 });
        _db.Customers.Add(new Customer { Code = "KH1", Name = "KH A", DebtLimit = 100000000 });
        _db.SaveChanges();

        _db.Products.Add(new Product
        {
            Sku = "SP01",
            Name = "Sản phẩm 1",
            CategoryId = 1,
            UnitId = 1,
            Specification = "Thùng",
            MinStockLevel = 5
        });
        _db.SaveChanges();
    }

    private static void AttachUser(ControllerBase controller, int userId = 1, string role = UserRoles.Admin)
    {
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role) };
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) }
        };
    }

    private async Task ConfirmInAsync(decimal qty, decimal importPrice, decimal salePrice, decimal paidAmount, string barcode = "BC-1")
    {
        var ctrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        AttachUser(ctrl, 1, UserRoles.Admin);
        var ok = Assert.IsType<OkObjectResult>(await ctrl.Create(new CreateStockInRequest(
            1, 1, null, paidAmount, null, null,
            new List<StockInItemRequest> { new(1, barcode, qty, importPrice, salePrice, null) })));
        var draftId = (int)ok.Value!.GetType().GetProperty("Id")!.GetValue(ok.Value)!;
        Assert.IsType<OkObjectResult>(await ctrl.Approve(draftId));
    }

    private async Task ConfirmOutAsync(int batchId, decimal qty, decimal unitPrice, decimal paidAmount)
    {
        var ctrl = new StockOutsController(_db, NullLogger<StockOutsController>.Instance);
        AttachUser(ctrl, 1, UserRoles.Admin);
        var ok = Assert.IsType<OkObjectResult>(await ctrl.Create(new CreateStockOutRequest(
            1, 1, null, paidAmount, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(batchId, null, qty, unitPrice) })));
        var draftId = (int)ok.Value!.GetType().GetProperty("Id")!.GetValue(ok.Value)!;
        Assert.IsType<OkObjectResult>(await ctrl.Approve(draftId));
    }

    [Fact]
    public async Task SalesReturn_ImmediateRefund_OnlyRefundsExcessOverRemainingDebt_AndPostsLedger()
    {
        await ConfirmInAsync(qty: 20, importPrice: 80000, salePrice: 100000, paidAmount: 0);
        // Export 10 * 100,000 = 1,000,000; paid 700,000 -> remaining debt = 300,000
        await ConfirmOutAsync(batchId: 1, qty: 10, unitPrice: 100000, paidAmount: 700000);

        var retCtrl = new StockReturnsController(_db, NullLogger<StockReturnsController>.Instance);
        AttachUser(retCtrl, 1, UserRoles.Admin);

        // Return 5 * 100,000 = 500,000 -> 300,000 clears debt, 200,000 refunded
        var res = Assert.IsType<OkObjectResult>(await retCtrl.CreateSalesReturn(new CreateSalesReturnRequest(
            StockOutId: 1,
            Reason: "Hàng lỗi",
            Details: new List<ReturnItemRequest> { new(1, 5, 100000) },
            AllowRefund: true,
            RefundMethod: "Cash"
        )));

        var json = JsonSerializer.SerializeToElement(res.Value);
        Assert.Equal(500000m, json.GetProperty("TotalAmount").GetDecimal());
        Assert.Equal(300000m, json.GetProperty("DebtReductionAmount").GetDecimal());
        Assert.Equal(200000m, json.GetProperty("RefundAmount").GetDecimal());
        Assert.Equal(RefundStatus.Refunded, json.GetProperty("RefundStatus").GetString());
        Assert.StartsWith("HT-KH-", json.GetProperty("RefundCode").GetString());

        var cust = await _db.Customers.FindAsync(1);
        Assert.Equal(0m, cust!.CurrentDebt);

        var stockOut = await _db.StockOuts.FindAsync(1);
        Assert.Equal(500000m, stockOut!.ReturnedAmount);
        Assert.Equal(200000m, stockOut.RefundedAmount);
        Assert.Equal(0m, stockOut.TotalAmount - stockOut.PaidAmount - stockOut.ReturnedAmount + stockOut.RefundedAmount);

        var refund = await _db.ReturnRefunds.SingleAsync();
        Assert.Equal(200000m, refund.Amount);
        Assert.Equal("Cash", refund.PaymentMethod);

        var ledger = await _db.DebtLedgerEntries.Where(e => e.CustomerId == 1).OrderBy(e => e.Id).ToListAsync();
        Assert.Contains(ledger, e => e.EntryType == DebtLedgerEntryTypes.SalesRefund && e.DebitAmount == 200000m && e.ReturnRefundId == refund.Id);
        Assert.Contains(ledger, e => e.EntryType == DebtLedgerEntryTypes.SalesReturn && e.CreditAmount == 500000m);
        Assert.All(ledger, e => Assert.True(e.BalanceAfter >= 0m));
        Assert.Equal(0m, ledger.Last().BalanceAfter);

        // Double refund on the same StockReturn must fail
        var secondRefund = await retCtrl.CreateRefund(1, new CreateReturnRefundRequest("Cash"));
        Assert.IsType<BadRequestObjectResult>(secondRefund);
    }

    [Fact]
    public async Task SalesReturn_PaidInvoiceWithAnotherUnpaidInvoice_RefundDoesNotAlterOtherInvoiceDebt()
    {
        await ConfirmInAsync(qty: 30, importPrice: 100, salePrice: 120, paidAmount: 0);
        await ConfirmOutAsync(batchId: 1, qty: 10, unitPrice: 120, paidAmount: 1200); // Invoice 1 fully paid
        await ConfirmOutAsync(batchId: 1, qty: 10, unitPrice: 120, paidAmount: 0);    // Invoice 2 unpaid (1200 debt)

        var retCtrl = new StockReturnsController(_db, NullLogger<StockReturnsController>.Instance);
        AttachUser(retCtrl, 1, UserRoles.Admin);

        var res = Assert.IsType<OkObjectResult>(await retCtrl.CreateSalesReturn(new CreateSalesReturnRequest(
            StockOutId: 1,
            Reason: "Hoàn tiền hàng lỗi",
            Details: new List<ReturnItemRequest> { new(1, 3, 120) },
            AllowRefund: true,
            RefundMethod: "BankTransfer"
        )));

        var json = JsonSerializer.SerializeToElement(res.Value);
        Assert.Equal(0m, json.GetProperty("DebtReductionAmount").GetDecimal());
        Assert.Equal(360m, json.GetProperty("RefundAmount").GetDecimal());
        Assert.Equal(RefundStatus.Refunded, json.GetProperty("RefundStatus").GetString());

        // Customer still owes exactly 1200 for Invoice 2
        Assert.Equal(1200m, (await _db.Customers.FindAsync(1))!.CurrentDebt);
        Assert.Equal(360m, (await _db.StockOuts.FindAsync(1))!.RefundedAmount);
    }

    [Fact]
    public async Task SalesReturn_TwoStepRefund_WarehouseCreatesPending_AccountantRefundsOnce_UniqueConstraintBlocksDuplicate()
    {
        await ConfirmInAsync(qty: 20, importPrice: 80000, salePrice: 100000, paidAmount: 0);
        await ConfirmOutAsync(batchId: 1, qty: 10, unitPrice: 100000, paidAmount: 700000); // Debt 300,000

        var retCtrl = new StockReturnsController(_db, NullLogger<StockReturnsController>.Instance);

        // Warehouse cannot issue direct cash refund
        AttachUser(retCtrl, 2, UserRoles.Warehouse);
        var forbidden = await retCtrl.CreateSalesReturn(new CreateSalesReturnRequest(
            1, "Trả", new List<ReturnItemRequest> { new(1, 5, 100000) },
            AllowRefund: true, RefundMethod: "Cash"));
        var obj403 = Assert.IsType<ObjectResult>(forbidden);
        Assert.Equal(403, obj403.StatusCode);

        // Warehouse creates pending refund return
        var pendingRes = Assert.IsType<OkObjectResult>(await retCtrl.CreateSalesReturn(new CreateSalesReturnRequest(
            1, "Chờ kế toán hoàn tiền", new List<ReturnItemRequest> { new(1, 5, 100000) },
            AllowRefund: true, RefundMethod: null)));
        var pendingJson = JsonSerializer.SerializeToElement(pendingRes.Value);
        var returnId = pendingJson.GetProperty("Id").GetInt32();
        Assert.Equal(RefundStatus.Pending, pendingJson.GetProperty("RefundStatus").GetString());
        Assert.Equal(300000m, pendingJson.GetProperty("DebtReductionAmount").GetDecimal());
        Assert.Equal(200000m, pendingJson.GetProperty("RefundAmount").GetDecimal());
        Assert.Equal(0m, (await _db.Customers.FindAsync(1))!.CurrentDebt);

        // Accountant processes refund voucher
        AttachUser(retCtrl, 3, UserRoles.Accountant);
        var refundRes = Assert.IsType<OkObjectResult>(await retCtrl.CreateRefund(
            returnId, new CreateReturnRefundRequest("BankTransfer", Note: "Chuyển khoản hoàn khách")));
        var refundJson = JsonSerializer.SerializeToElement(refundRes.Value);
        Assert.Equal(200000m, refundJson.GetProperty("Amount").GetDecimal());
        Assert.StartsWith("HT-KH-", refundJson.GetProperty("Code").GetString());

        Assert.Equal(RefundStatus.Refunded, (await _db.StockReturns.FindAsync(returnId))!.RefundStatus);
        Assert.Equal(200000m, (await _db.StockOuts.FindAsync(1))!.RefundedAmount);
        Assert.Equal(0m, (await _db.Customers.FindAsync(1))!.CurrentDebt);

        // Second refund attempt rejected
        Assert.IsType<BadRequestObjectResult>(await retCtrl.CreateRefund(returnId, new CreateReturnRefundRequest("Cash")));

        // DB unique constraint on StockReturnId blocks duplicate ReturnRefund even from a concurrent DbContext
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        await using var otherDb = new AppDbContext(options);
        otherDb.ReturnRefunds.Add(new ReturnRefund
        {
            Code = "HT-DUP-001",
            TargetType = PaymentTargetTypes.Customer,
            StockReturnId = returnId,
            CustomerId = 1,
            StockOutId = 1,
            Amount = 200000m,
            PaymentMethod = "Cash",
            UserId = 3
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => otherDb.SaveChangesAsync());
    }

    [Fact]
    public async Task PurchaseReturn_RefundFromSupplier_UpdatesSupplierDebtLedgerAndPreventsOverRefund()
    {
        // StockIn 10 * 100,000 = 1,000,000; paid 600,000 -> debt to supplier = 400,000
        await ConfirmInAsync(qty: 10, importPrice: 100000, salePrice: 120000, paidAmount: 600000);

        var retCtrl = new StockReturnsController(_db, NullLogger<StockReturnsController>.Instance);
        AttachUser(retCtrl, 1, UserRoles.Admin);

        // Return 7 * 100,000 = 700,000 -> 400,000 reduces supplier debt, 300,000 refunded by supplier
        var res1 = Assert.IsType<OkObjectResult>(await retCtrl.CreatePurchaseReturn(new CreatePurchaseReturnRequest(
            StockInId: 1,
            Reason: "Hàng hỏng trả NCC",
            Details: new List<ReturnItemRequest> { new(1, 7, 100000) },
            AllowRefund: true,
            RefundMethod: "BankTransfer"
        )));
        var json1 = JsonSerializer.SerializeToElement(res1.Value);
        Assert.Equal(400000m, json1.GetProperty("DebtReductionAmount").GetDecimal());
        Assert.Equal(300000m, json1.GetProperty("RefundAmount").GetDecimal());
        Assert.Equal(RefundStatus.Refunded, json1.GetProperty("RefundStatus").GetString());
        Assert.StartsWith("HT-NCC-", json1.GetProperty("RefundCode").GetString());

        Assert.Equal(0m, (await _db.Suppliers.FindAsync(1))!.CurrentDebt);
        Assert.Equal(300000m, (await _db.StockIns.FindAsync(1))!.RefundedAmount);
        Assert.Equal(3m, (await _db.InventoryBatches.FindAsync(1))!.RemainingQuantity);

        // Return remaining 3 * 100,000 = 300,000 -> refunds remaining 300,000 (total refunded 600,000 == PaidAmount)
        var res2 = Assert.IsType<OkObjectResult>(await retCtrl.CreatePurchaseReturn(new CreatePurchaseReturnRequest(
            StockInId: 1,
            Reason: "Trả phần còn lại",
            Details: new List<ReturnItemRequest> { new(1, 3, 100000) },
            AllowRefund: true,
            RefundMethod: "Cash"
        )));
        var json2 = JsonSerializer.SerializeToElement(res2.Value);
        Assert.Equal(0m, json2.GetProperty("DebtReductionAmount").GetDecimal());
        Assert.Equal(300000m, json2.GetProperty("RefundAmount").GetDecimal());
        Assert.Equal(600000m, (await _db.StockIns.FindAsync(1))!.RefundedAmount);

        var supplierLedger = await _db.DebtLedgerEntries.Where(e => e.SupplierId == 1).OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(2, supplierLedger.Count(e => e.EntryType == DebtLedgerEntryTypes.PurchaseRefund));
        Assert.All(supplierLedger, e => Assert.True(e.BalanceAfter >= 0m));
        Assert.Equal(0m, supplierLedger.Last().BalanceAfter);

        // Paginated GET /refunds returns both refund vouchers
        var refundsRes = Assert.IsType<OkObjectResult>(await retCtrl.GetRefunds(PaymentTargetTypes.Supplier));
        var refundsJson = JsonSerializer.SerializeToElement(refundsRes.Value);
        Assert.Equal(2, refundsJson.GetProperty("TotalCount").GetInt32());
    }

    [Fact]
    public async Task LockedAccountingPeriod_BlocksReturnAndRefundCreation()
    {
        await ConfirmInAsync(qty: 20, importPrice: 100000, salePrice: 120000, paidAmount: 500000);
        await ConfirmOutAsync(batchId: 1, qty: 10, unitPrice: 120000, paidAmount: 1200000);

        var retCtrl = new StockReturnsController(_db, NullLogger<StockReturnsController>.Instance);
        AttachUser(retCtrl, 1, UserRoles.Admin);

        // Create a pending return in an open period first
        var pendingRes = Assert.IsType<OkObjectResult>(await retCtrl.CreateSalesReturn(new CreateSalesReturnRequest(
            1, "Trả hàng", new List<ReturnItemRequest> { new(1, 2, 120000) },
            AllowRefund: true, RefundMethod: null)));
        var returnId = JsonSerializer.SerializeToElement(pendingRes.Value).GetProperty("Id").GetInt32();

        // Lock current period (Vietnam business timezone)
        var now = DateTime.UtcNow;
        var bizNow = DebtLedgerService.ToBusinessTime(now);
        _db.AccountingPeriods.Add(new AccountingPeriod
        {
            Year = bizNow.Year,
            Month = bizNow.Month,
            PeriodKey = $"{bizNow:yyyy-MM}",
            IsLocked = true
        });
        await _db.SaveChangesAsync();

        // Refund in locked period must be blocked
        var blockedRefund = await retCtrl.CreateRefund(returnId, new CreateReturnRefundRequest("Cash", RefundDate: now));
        Assert.IsType<BadRequestObjectResult>(blockedRefund);
        Assert.Equal(RefundStatus.Pending, (await _db.StockReturns.FindAsync(returnId))!.RefundStatus);
        Assert.Empty(await _db.ReturnRefunds.ToListAsync());

        // New sales return with refund in locked period must also be blocked
        var blockedReturn = await retCtrl.CreateSalesReturn(new CreateSalesReturnRequest(
            1, "Trả trong kỳ khóa", new List<ReturnItemRequest> { new(1, 1, 120000) },
            AllowRefund: true, RefundMethod: "Cash", ReturnDate: now));
        Assert.IsType<BadRequestObjectResult>(blockedReturn);

        // New purchase return with refund in locked period must also be blocked
        var blockedPurchaseReturn = await retCtrl.CreatePurchaseReturn(new CreatePurchaseReturnRequest(
            1, "Trả NCC trong kỳ khóa", new List<ReturnItemRequest> { new(1, 1, 100000) },
            AllowRefund: true, RefundMethod: "Cash", ReturnDate: now));
        Assert.IsType<BadRequestObjectResult>(blockedPurchaseReturn);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
