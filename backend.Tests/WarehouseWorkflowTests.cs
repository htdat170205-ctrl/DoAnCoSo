using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Controllers;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Tests;

public class WarehouseWorkflowTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public WarehouseWorkflowTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();
        SeedMinimalData().Wait();
    }

    private async Task SeedMinimalData()
    {
        var user = new User { Username = "tester", PasswordHash = "hash", FullName = "Tester", Role = UserRoles.Admin };
        var wh1 = new Warehouse { Code = "KHO-1", Name = "Kho 1" };
        var wh2 = new Warehouse { Code = "KHO-2", Name = "Kho 2" };
        var cat = new Category { Name = "Thực phẩm" };
        var unit = new Unit { Name = "Thùng", Symbol = "thùng" };
        var sup = new Supplier { Code = "NCC1", Name = "NCC Acecook", DebtLimit = 50000000 };
        var cust = new Customer { Code = "KH1", Name = "Siêu thị ABC", DebtLimit = 50000000 };

        _db.Users.Add(user);
        _db.Warehouses.AddRange(wh1, wh2);
        _db.Categories.Add(cat);
        _db.Units.Add(unit);
        _db.Suppliers.Add(sup);
        _db.Customers.Add(cust);
        await _db.SaveChangesAsync();

        var prod = new Product
        {
            Sku = "SP01",
            Name = "Mì Hảo Hảo tôm chua cay",
            CategoryId = cat.Id,
            UnitId = unit.Id,
            Specification = "Thùng 30 gói",
            MinStockLevel = 10
        };
        _db.Products.Add(prod);
        await _db.SaveChangesAsync();
    }

    private static void AttachUser(ControllerBase controller, int userId = 1)
    {
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, UserRoles.Admin) };
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) }
        };
    }

    [Fact]
    public async Task StockIn_CreatesBatch_UpdatesDebt_AndLogsStockCard()
    {
        var ctrl = new StockInsController(_db);
        AttachUser(ctrl);

        var res = await ctrl.Create(new CreateStockInRequest(
            WarehouseId: 1,
            SupplierId: 1,
            ImportDate: DateTime.UtcNow,
            PaidAmount: 1000000,
            DueDate: DateTime.UtcNow.AddDays(15),
            Note: "Test nhập lô",
            Details: new List<StockInItemRequest>
            {
                new(ProductId: 1, Barcode: "BC-001", Quantity: 50, ImportPrice: 100000, SalePrice: 120000, ExpiryDate: DateTime.UtcNow.AddMonths(6))
            }
        ));

        Assert.IsType<OkObjectResult>(res);
        var batch = await _db.InventoryBatches.SingleAsync();
        Assert.Equal(50, batch.RemainingQuantity);
        Assert.Equal("BC-001", batch.Barcode);

        var sup = await _db.Suppliers.FindAsync(1);
        Assert.Equal(4000000, sup!.CurrentDebt); // 5,000,000 - 1,000,000

        var card = await _db.StockCardEntries.SingleAsync();
        Assert.Equal(StockCardTransactionTypes.In, card.TransactionType);
        Assert.Equal(50, card.QuantityChange);
    }

    [Fact]
    public async Task StockOut_OverExport_ReturnsBadRequest()
    {
        var inCtrl = new StockInsController(_db);
        AttachUser(inCtrl);
        await inCtrl.Create(new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-01", 10, 100000, 120000, null) }));

        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        var res = await outCtrl.Create(new CreateStockOutRequest(
            WarehouseId: 1,
            CustomerId: 1,
            ExportDate: null,
            PaidAmount: 0,
            DueDate: null,
            Note: null,
            ExportMode: "MANUAL",
            Details: new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 15, UnitPrice: 120000) }
        ));

        Assert.IsType<BadRequestObjectResult>(res);
        var batch = await _db.InventoryBatches.FindAsync(1);
        Assert.Equal(10, batch!.RemainingQuantity);
    }

    [Fact]
    public async Task StockOut_FEFO_AllocatesNearestExpiryFirst()
    {
        var inCtrl = new StockInsController(_db);
        AttachUser(inCtrl);
        // Lô 1: nhập trước nhưng hạn dài hơn (10 tháng)
        await inCtrl.Create(new CreateStockInRequest(1, 1, DateTime.UtcNow.AddDays(-5), 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-FAR", 20, 100000, 120000, DateTime.UtcNow.AddMonths(10)) }));
        // Lô 2: nhập sau nhưng hạn ngắn hơn (1 tháng) -> FEFO phải xuất lô này trước!
        await inCtrl.Create(new CreateStockInRequest(1, 1, DateTime.UtcNow.AddDays(-1), 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-NEAR", 15, 105000, 125000, DateTime.UtcNow.AddMonths(1)) }));

        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        var res = await outCtrl.Create(new CreateStockOutRequest(
            WarehouseId: 1,
            CustomerId: 1,
            ExportDate: null,
            PaidAmount: 0,
            DueDate: null,
            Note: null,
            ExportMode: "FEFO",
            Details: new List<StockOutItemRequest> { new(InventoryBatchId: null, ProductId: 1, Quantity: 20, UnitPrice: null) }
        ));

        Assert.IsType<OkObjectResult>(res);
        var nearBatch = await _db.InventoryBatches.FirstAsync(b => b.Barcode == "BC-NEAR");
        var farBatch = await _db.InventoryBatches.FirstAsync(b => b.Barcode == "BC-FAR");
        Assert.Equal(0, nearBatch.RemainingQuantity);  // Xuất hết 15 thùng ở lô cận date
        Assert.Equal(15, farBatch.RemainingQuantity);  // Lấy tiếp 5 thùng ở lô xa date -> còn 15
    }

    [Fact]
    public async Task Reservation_ProtectsAvailableStock_AndFulfillReleasesAndExports()
    {
        var inCtrl = new StockInsController(_db);
        AttachUser(inCtrl);
        await inCtrl.Create(new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-RES", 50, 100000, 120000, null) }));

        var resCtrl = new StockReservationsController(_db);
        AttachUser(resCtrl);
        var reserveRes = await resCtrl.Create(new CreateReservationRequest(
            WarehouseId: 1,
            CustomerId: 1,
            ExpiresAt: DateTime.UtcNow.AddDays(2),
            Note: "Giữ chỗ cho đơn VIP",
            Details: new List<ReservationItemRequest> { new(InventoryBatchId: 1, Quantity: 30, UnitPrice: 120000) }
        ));
        Assert.IsType<OkObjectResult>(reserveRes);

        // Thử xuất thường 25 thùng -> phải bị chặn vì tồn khả dụng chỉ còn 50 - 30 = 20
        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        var blockedOut = await outCtrl.Create(new CreateStockOutRequest(1, 1, null, 0, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 25, UnitPrice: 120000) }));
        Assert.IsType<BadRequestObjectResult>(blockedOut);

        // Fulfill đơn giữ chỗ -> giải phóng 30 thùng và xuất kho thành công
        var fulfillRes = await resCtrl.Fulfill(1);
        Assert.IsType<OkObjectResult>(fulfillRes);

        var batch = await _db.InventoryBatches.FindAsync(1);
        Assert.Equal(0, batch!.ReservedQuantity);
        Assert.Equal(20, batch.RemainingQuantity);
    }

    [Fact]
    public async Task StockTransfer_MovesBatchBetweenWarehouses_AndLogsBothStockCards()
    {
        var inCtrl = new StockInsController(_db);
        AttachUser(inCtrl);
        await inCtrl.Create(new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-TRF", 40, 100000, 120000, null) }));

        var trfCtrl = new StockTransfersController(_db);
        AttachUser(trfCtrl);
        var res = await trfCtrl.Create(new CreateStockTransferRequest(
            SourceWarehouseId: 1,
            DestinationWarehouseId: 2,
            TransferDate: null,
            Note: "Chuyển sang Kho 2",
            Details: new List<StockTransferItemRequest> { new(InventoryBatchId: 1, Quantity: 15) }
        ));

        Assert.IsType<OkObjectResult>(res);
        var batches = await _db.InventoryBatches.OrderBy(b => b.Id).ToListAsync();
        Assert.Equal(2, batches.Count);
        Assert.Equal(25, batches[0].RemainingQuantity); // Kho 1 còn 25
        Assert.Equal(15, batches[1].RemainingQuantity); // Kho 2 nhận 15
        Assert.Equal(2, batches[1].WarehouseId);
        Assert.Equal("BC-TRF", batches[1].Barcode);
    }

    [Fact]
    public async Task SalesReturn_RestoresBatchStock_AndReducesCustomerDebt()
    {
        var inCtrl = new StockInsController(_db);
        AttachUser(inCtrl);
        await inCtrl.Create(new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-RET", 30, 100000, 120000, null) }));

        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        await outCtrl.Create(new CreateStockOutRequest(1, 1, null, 0, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 10, UnitPrice: 120000) }));

        var retCtrl = new StockReturnsController(_db);
        AttachUser(retCtrl);
        var res = await retCtrl.CreateSalesReturn(new CreateSalesReturnRequest(
            StockOutId: 1,
            Reason: "Khách trả 3 thùng lỗi",
            Details: new List<ReturnItemRequest> { new(InventoryBatchId: 1, Quantity: 3, UnitPrice: 120000) }
        ));

        Assert.IsType<OkObjectResult>(res);
        var batch = await _db.InventoryBatches.FindAsync(1);
        Assert.Equal(23, batch!.RemainingQuantity); // 30 - 10 + 3 = 23

        var cust = await _db.Customers.FindAsync(1);
        Assert.Equal(840000, cust!.CurrentDebt); // 1,200,000 - 360,000
    }

    [Fact]
    public async Task DebtPayment_OverPayment_ReturnsBadRequest()
    {
        var inCtrl = new StockInsController(_db);
        AttachUser(inCtrl);
        await inCtrl.Create(new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-DEBT", 10, 100000, 120000, null) })); // Nợ NCC = 1,000,000

        var debtCtrl = new DebtsController(_db);
        AttachUser(debtCtrl);
        var res = await debtCtrl.CreatePayment(new CreatePaymentRequest(
            TargetType: PaymentTargetTypes.Supplier,
            CustomerId: null,
            SupplierId: 1,
            StockOutId: null,
            StockInId: null,
            Amount: 1500000, // Vượt nợ 1,000,000
            PaymentDate: null,
            PaymentMethod: "Cash",
            Note: null
        ));

        Assert.IsType<BadRequestObjectResult>(res);
    }

    [Fact]
    public async Task DebtLedger_PartialFifoAllocation_AndPeriodLock_WorkCorrectly()
    {
        var inCtrl = new StockInsController(_db);
        AttachUser(inCtrl);
        await inCtrl.Create(new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-LEDGER", 50, 100000, 120000, null) }));

        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        // Tạo 2 hóa đơn xuất cho KH1: HĐ1 = 1,200,000, HĐ2 = 2,400,000 (Tổng nợ = 3,600,000)
        await outCtrl.Create(new CreateStockOutRequest(1, 1, DateTime.UtcNow.AddDays(-45), 0, DateTime.UtcNow.AddDays(-35), null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 10, UnitPrice: 120000) }));
        await outCtrl.Create(new CreateStockOutRequest(1, 1, DateTime.UtcNow.AddDays(-10), 0, DateTime.UtcNow.AddDays(5), null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 20, UnitPrice: 120000) }));

        var debtCtrl = new DebtsController(_db);
        AttachUser(debtCtrl);

        // Thanh toán từng phần 1,500,000 -> tự động cấn trừ hết HĐ1 (1,200,000) + 300,000 vào HĐ2
        var payRes = await debtCtrl.CreatePayment(new CreatePaymentRequest(
            PaymentTargetTypes.Customer, 1, null, null, null, 1500000, null, "BankTransfer", "Thanh toán FIFO"));
        Assert.IsType<OkObjectResult>(payRes);

        var out1 = await _db.StockOuts.FindAsync(1);
        var out2 = await _db.StockOuts.FindAsync(2);
        Assert.Equal(1200000, out1!.PaidAmount);
        Assert.Equal(300000, out2!.PaidAmount);

        var ledgerEntries = await _db.DebtLedgerEntries.Where(e => e.CustomerId == 1).OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(3, ledgerEntries.Count); // 2 InvoiceOut + 1 PaymentReceipt
        Assert.Equal(2100000, ledgerEntries.Last().BalanceAfter);

        // Khóa kỳ tháng hiện tại -> chặn phát sinh thanh toán mới trong kỳ đã khóa
        var now = DateTime.UtcNow;
        var lockRes = await debtCtrl.LockPeriod(new LockPeriodRequest(now.Year, now.Month, "Chốt sổ tháng"));
        Assert.IsType<OkObjectResult>(lockRes);

        var blockedPay = await debtCtrl.CreatePayment(new CreatePaymentRequest(
            PaymentTargetTypes.Customer, 1, null, null, null, 100000, now, "Cash", "Thử trả trong kỳ khóa"));
        Assert.IsType<BadRequestObjectResult>(blockedPay);
    }

    [Fact]
    public async Task CreditScoring_EvaluatesRiskyVsReliableCustomer_AndAppliesSuggestedLimit()
    {
        var inCtrl = new StockInsController(_db);
        AttachUser(inCtrl);
        await inCtrl.Create(new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-AI", 100, 100000, 120000, null) }));

        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        // KH1 có 2 hóa đơn quá hạn chưa trả -> điểm thấp, cảnh báo FREEZE/DECREASE
        await outCtrl.Create(new CreateStockOutRequest(1, 1, DateTime.UtcNow.AddDays(-50), 0, DateTime.UtcNow.AddDays(-35), null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 10, UnitPrice: 120000) }));
        await outCtrl.Create(new CreateStockOutRequest(1, 1, DateTime.UtcNow.AddDays(-30), 0, DateTime.UtcNow.AddDays(-15), null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 15, UnitPrice: 120000) }));

        // Tạo KH2 uy tín: thanh toán ngay đầy đủ, không trễ hạn
        var cust2 = new Customer { Code = "KH2", Name = "Khách hàng Uy Tín", DebtLimit = 20000000 };
        _db.Customers.Add(cust2);
        await _db.SaveChangesAsync();

        await outCtrl.Create(new CreateStockOutRequest(1, cust2.Id, DateTime.UtcNow.AddDays(-5), 2400000, DateTime.UtcNow.AddDays(10), null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 20, UnitPrice: 120000) }));

        var scoreCtrl = new CreditScoringController(_db);
        AttachUser(scoreCtrl);

        var actionResult = await scoreCtrl.GetCustomerScores();
        var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
        var scores = Assert.IsAssignableFrom<IEnumerable<WarehouseDebt.Api.Services.CreditScoreResult>>(okResult.Value).ToList();

        var risky = scores.First(s => s.PartnerId == 1);
        var reliable = scores.First(s => s.PartnerId == cust2.Id);

        Assert.True(reliable.ReliabilityScore > risky.ReliabilityScore);
        Assert.Equal(2, risky.OverdueCount);
        Assert.NotEmpty(risky.Reasons);
        Assert.Equal(5, risky.Contributions.Count);
        Assert.True(risky.RecommendationAction is "DECREASE" or "FREEZE");

        // Áp dụng hạn mức đề xuất cho KH2
        var applyRes = await scoreCtrl.ApplyLimit(new ApplyCreditLimitRequest(
            PaymentTargetTypes.Customer, cust2.Id, reliable.SuggestedDebtLimit, "Test apply"));
        Assert.IsType<OkObjectResult>(applyRes);

        var updatedCust2 = await _db.Customers.FindAsync(cust2.Id);
        Assert.Equal(reliable.SuggestedDebtLimit, updatedCust2!.DebtLimit);
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == "ApplyCreditLimit" && a.EntityId == "KH2"));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
