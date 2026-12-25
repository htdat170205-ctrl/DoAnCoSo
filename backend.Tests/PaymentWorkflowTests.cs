using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using QuestPDF.Infrastructure;
using WarehouseDebt.Api.Controllers;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Tests;

public class PaymentWorkflowTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly AppDbContext _db;

    public PaymentWorkflowTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(_options);
        _db.Database.EnsureCreated();

        _db.Users.AddRange(
            new User { Username = "admin1", PasswordHash = "hash", FullName = "Admin 1", Role = UserRoles.Admin },
            new User { Username = "admin2", PasswordHash = "hash", FullName = "Admin 2", Role = UserRoles.Admin },
            new User { Username = "ketoan", PasswordHash = "hash", FullName = "Kế toán", Role = UserRoles.Accountant }
        );
        _db.Warehouses.Add(new Warehouse { Code = "KHO-1", Name = "Kho 1" });
        _db.Categories.Add(new Category { Name = "Thực phẩm" });
        _db.Units.Add(new WarehouseDebt.Api.Models.Unit { Name = "Thùng", Symbol = "thùng" });
        _db.Suppliers.Add(new Supplier { Code = "NCC1", Name = "NCC Test", DebtLimit = 50_000_000 });
        _db.Customers.Add(new Customer { Code = "KH1", Name = "KH Test", DebtLimit = 50_000_000 });
        _db.SaveChanges();

        _db.Products.Add(new Product { Sku = "SP01", Name = "Mì gói", CategoryId = 1, UnitId = 1 });
        _db.SaveChanges();
    }

    private static void AttachUser(ControllerBase controller, int userId, string role)
    {
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role) };
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) }
        };
    }

    private static int GetId(IActionResult result)
    {
        var ok = Assert.IsType<OkObjectResult>(result);
        var json = JsonSerializer.Serialize(ok.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return JsonDocument.Parse(json).RootElement.GetProperty("id").GetInt32();
    }

    private async Task SeedCustomerAndSupplierDebt()
    {
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        AttachUser(inCtrl, 1, UserRoles.Admin);
        var inDraftId = GetId(await inCtrl.Create(new CreateStockInRequest(
            1, 1, DateTime.UtcNow.AddDays(-5), 0, DateTime.UtcNow.AddDays(15), null,
            new List<StockInItemRequest> { new(1, "BC-P1", 20, 100_000, 150_000, null) })));
        Assert.IsType<OkObjectResult>(await inCtrl.Approve(inDraftId));

        var outCtrl = new StockOutsController(_db, NullLogger<StockOutsController>.Instance);
        AttachUser(outCtrl, 1, UserRoles.Admin);
        var outDraftId = GetId(await outCtrl.Create(new CreateStockOutRequest(
            1, 1, DateTime.UtcNow.AddDays(-3), 0, DateTime.UtcNow.AddDays(10), null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 10, UnitPrice: 150_000) })));
        Assert.IsType<OkObjectResult>(await outCtrl.Approve(outDraftId));
    }

    [Fact]
    public async Task CreatePayment_StaysPending_EnforcesFourEyes_AndApprovesOnce()
    {
        await SeedCustomerAndSupplierDebt(); // Customer debt = 1,500,000

        var ctrl = new DebtsController(_db, NullLogger<DebtsController>.Instance);
        AttachUser(ctrl, 1, UserRoles.Admin); // Admin 1 creates

        var payId = GetId(await ctrl.CreatePayment(new CreatePaymentRequest(
            PaymentTargetTypes.Customer, 1, null, null, null, 500_000, DateTime.UtcNow.AddDays(-1), "Cash", "Thu đợt 1")));

        // Debt and allocations must NOT change while Pending
        Assert.Equal(1_500_000m, (await _db.Customers.FindAsync(1))!.CurrentDebt);
        Assert.Equal(0m, (await _db.StockOuts.FindAsync(1))!.PaidAmount);
        Assert.Empty(await _db.PaymentAllocations.ToListAsync());

        // Creator Admin 1 cannot approve or reject own payment -> 403
        var selfApprove = Assert.IsType<ObjectResult>(await ctrl.ApprovePayment(payId));
        Assert.Equal(403, selfApprove.StatusCode);
        var selfReject = Assert.IsType<ObjectResult>(await ctrl.RejectPayment(payId, new ActionReasonRequest("Tự từ chối")));
        Assert.Equal(403, selfReject.StatusCode);

        // Different Admin 2 approves -> debt updates, allocation & ledger recorded
        AttachUser(ctrl, 2, UserRoles.Admin);
        Assert.IsType<OkObjectResult>(await ctrl.ApprovePayment(payId));
        Assert.Equal(1_000_000m, (await _db.Customers.FindAsync(1))!.CurrentDebt);
        Assert.Equal(500_000m, (await _db.StockOuts.FindAsync(1))!.PaidAmount);
        Assert.Single(await _db.PaymentAllocations.ToListAsync());
        Assert.Equal(2, await _db.DebtLedgerEntries.CountAsync(e => e.CustomerId == 1));
        Assert.Contains(await _db.AuditLogs.ToListAsync(), a => a.Action == "APPROVE_PAYMENT");

        // Second approve attempt blocked
        Assert.IsType<BadRequestObjectResult>(await ctrl.ApprovePayment(payId));
    }

    [Fact]
    public async Task RejectPayment_RequiresReason_AndPreservesDebt()
    {
        await SeedCustomerAndSupplierDebt();
        var ctrl = new DebtsController(_db, NullLogger<DebtsController>.Instance);
        AttachUser(ctrl, 3, UserRoles.Accountant);

        var payId = GetId(await ctrl.CreatePayment(new CreatePaymentRequest(
            PaymentTargetTypes.Supplier, null, 1, null, null, 400_000, null, "BankTransfer", "Chi NCC")));

        AttachUser(ctrl, 1, UserRoles.Admin);
        Assert.IsType<BadRequestObjectResult>(await ctrl.RejectPayment(payId, new ActionReasonRequest("   ")));
        Assert.IsType<OkObjectResult>(await ctrl.RejectPayment(payId, new ActionReasonRequest("Sai số tài khoản thụ hưởng")));

        var payment = await _db.Payments.FindAsync(payId);
        Assert.Equal(PaymentStatus.Rejected, payment!.Status);
        Assert.Equal("Sai số tài khoản thụ hưởng", payment.RejectionReason);
        Assert.Equal(2_000_000m, (await _db.Suppliers.FindAsync(1))!.CurrentDebt);
        Assert.Contains(await _db.AuditLogs.ToListAsync(), a => a.Action == "REJECT_PAYMENT" && a.Details!.Contains("Sai số tài khoản"));
    }

    [Fact]
    public async Task CancelApprovedPayment_AppendsReversalEntry_RequiresReason_RespectsLock_AndBlocksAfterReturnOrRefund()
    {
        await SeedCustomerAndSupplierDebt();
        var ctrl = new DebtsController(_db, NullLogger<DebtsController>.Instance);
        AttachUser(ctrl, 3, UserRoles.Accountant);

        var pay1Id = GetId(await ctrl.CreatePayment(new CreatePaymentRequest(
            PaymentTargetTypes.Customer, 1, null, null, null, 600_000, DateTime.UtcNow.AddDays(-2), "Cash", "Thu 1")));
        AttachUser(ctrl, 1, UserRoles.Admin);
        Assert.IsType<OkObjectResult>(await ctrl.ApprovePayment(pay1Id));
        Assert.Equal(900_000m, (await _db.Customers.FindAsync(1))!.CurrentDebt);

        // Missing reason -> 400
        Assert.IsType<BadRequestObjectResult>(await ctrl.CancelPayment(pay1Id, new ActionReasonRequest("")));

        // Cancel with reason -> reversal entry appended, payment preserved as Cancelled, debt restored to 1,500,000
        Assert.IsType<OkObjectResult>(await ctrl.CancelPayment(pay1Id, new ActionReasonRequest("Khách chuyển nhầm tài khoản")));
        var pay1 = await _db.Payments.FindAsync(pay1Id);
        Assert.NotNull(pay1);
        Assert.Equal(PaymentStatus.Cancelled, pay1!.Status);
        Assert.Equal("Khách chuyển nhầm tài khoản", pay1.CancellationReason);
        Assert.Equal(1_500_000m, (await _db.Customers.FindAsync(1))!.CurrentDebt);
        Assert.Equal(0m, (await _db.StockOuts.FindAsync(1))!.PaidAmount);

        var reversal = await _db.DebtLedgerEntries.OrderByDescending(e => e.Id).FirstAsync(e => e.CustomerId == 1);
        Assert.Equal(DebtLedgerEntryTypes.PaymentReceiptReversal, reversal.EntryType);
        Assert.Equal(600_000m, reversal.DebitAmount);
        Assert.Equal(1_500_000m, reversal.BalanceAfter);

        // Create & approve a second payment (1,000,000 out of 1,500,000), then record a SalesReturn after it -> cancelling payment MUST be blocked
        AttachUser(ctrl, 3, UserRoles.Accountant);
        var pay2Id = GetId(await ctrl.CreatePayment(new CreatePaymentRequest(
            PaymentTargetTypes.Customer, 1, null, null, null, 1_000_000, DateTime.UtcNow.AddDays(-1), "Cash", "Thu đợt 2")));
        AttachUser(ctrl, 1, UserRoles.Admin);
        Assert.IsType<OkObjectResult>(await ctrl.ApprovePayment(pay2Id));

        var retCtrl = new StockReturnsController(_db, NullLogger<StockReturnsController>.Instance);
        AttachUser(retCtrl, 1, UserRoles.Admin);
        Assert.IsType<OkObjectResult>(await retCtrl.CreateSalesReturn(new CreateSalesReturnRequest(
            StockOutId: 1,
            Reason: "Hàng móp méo",
            Details: new List<ReturnItemRequest> { new(1, 2, 150_000) })));

        // Blocked because invoice had return after payment
        var blockedCancel = Assert.IsType<BadRequestObjectResult>(
            await ctrl.CancelPayment(pay2Id, new ActionReasonRequest("Thử hủy sau khi đã trả hàng")));
        Assert.Contains("trả hàng", blockedCancel.Value!.ToString()!);

        // Also verify blocked when refund is issued later on a supplier invoice
        AttachUser(ctrl, 3, UserRoles.Accountant);
        var supPayRefundId = GetId(await ctrl.CreatePayment(new CreatePaymentRequest(
            PaymentTargetTypes.Supplier, null, 1, null, null, 2_000_000, DateTime.UtcNow.AddDays(-2), "BankTransfer", "Chi đủ NCC")));
        AttachUser(ctrl, 1, UserRoles.Admin);
        Assert.IsType<OkObjectResult>(await ctrl.ApprovePayment(supPayRefundId));

        // Return 2 units (200,000) with deferred refund, then process refund -> supplier payment cancellation blocked
        Assert.IsType<OkObjectResult>(await retCtrl.CreatePurchaseReturn(new CreatePurchaseReturnRequest(
            StockInId: 1,
            Reason: "Trả NCC lỗi",
            Details: new List<ReturnItemRequest> { new(1, 2, 100_000) },
            AllowRefund: true,
            RefundMethod: "Cash")));
        Assert.IsType<BadRequestObjectResult>(
            await ctrl.CancelPayment(supPayRefundId, new ActionReasonRequest("Thử hủy sau khi đã hoàn tiền")));

        // Locked period blocks cancellation too (create a new customer invoice + payment to test period lock cleanly)
        var outCtrl = new StockOutsController(_db, NullLogger<StockOutsController>.Instance);
        AttachUser(outCtrl, 1, UserRoles.Admin);
        var out2Draft = GetId(await outCtrl.Create(new CreateStockOutRequest(
            1, 1, DateTime.UtcNow, 0, DateTime.UtcNow.AddDays(10), null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 2, UnitPrice: 150_000) })));
        Assert.IsType<OkObjectResult>(await outCtrl.Approve(out2Draft));

        AttachUser(ctrl, 3, UserRoles.Accountant);
        var lockPayId = GetId(await ctrl.CreatePayment(new CreatePaymentRequest(
            PaymentTargetTypes.Customer, 1, null, 2, null, 100_000, DateTime.UtcNow, "Cash", "Thu kỳ hiện tại")));
        AttachUser(ctrl, 1, UserRoles.Admin);
        Assert.IsType<OkObjectResult>(await ctrl.ApprovePayment(lockPayId));

        var bizNow = DebtLedgerService.ToBusinessTime(DateTime.UtcNow);
        Assert.IsType<OkObjectResult>(await ctrl.LockPeriod(new LockPeriodRequest(bizNow.Year, bizNow.Month, "Chốt kỳ")));
        Assert.IsType<BadRequestObjectResult>(await ctrl.CancelPayment(lockPayId, new ActionReasonRequest("Hủy trong kỳ khóa")));
    }

    [Fact]
    public async Task ExportPaymentPdf_ReturnsValidPdf_ForReceiptAndDisbursement()
    {
        await SeedCustomerAndSupplierDebt();
        var ctrl = new DebtsController(_db, NullLogger<DebtsController>.Instance);
        AttachUser(ctrl, 3, UserRoles.Accountant);

        var custPayId = GetId(await ctrl.CreatePayment(new CreatePaymentRequest(
            PaymentTargetTypes.Customer, 1, null, null, null, 300_000, null, "Cash", "Thu PDF")));
        var supPayId = GetId(await ctrl.CreatePayment(new CreatePaymentRequest(
            PaymentTargetTypes.Supplier, null, 1, null, null, 400_000, null, "BankTransfer", "Chi PDF")));

        AttachUser(ctrl, 1, UserRoles.Admin);
        Assert.IsType<OkObjectResult>(await ctrl.ApprovePayment(custPayId));
        Assert.IsType<OkObjectResult>(await ctrl.ApprovePayment(supPayId));

        var pdf1 = Assert.IsType<FileContentResult>(await ctrl.ExportPaymentPdf(custPayId));
        Assert.Equal("application/pdf", pdf1.ContentType);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf1.FileContents, 0, 5));

        var pdf2 = Assert.IsType<FileContentResult>(await ctrl.ExportPaymentPdf(supPayId));
        Assert.Equal("application/pdf", pdf2.ContentType);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdf2.FileContents, 0, 5));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
