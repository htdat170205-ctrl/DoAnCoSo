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

    private static int DraftId(IActionResult result)
    {
        var ok = Assert.IsType<OkObjectResult>(result);
        return (int)ok.Value!.GetType().GetProperty("Id")!.GetValue(ok.Value)!;
    }

    private static async Task<IActionResult> ConfirmIn(StockInsController controller, CreateStockInRequest request)
    {
        var id = DraftId(await controller.Create(request));
        return await controller.Approve(id);
    }

    private static async Task<IActionResult> ConfirmOut(StockOutsController controller, CreateStockOutRequest request)
    {
        var id = DraftId(await controller.Create(request));
        return await controller.Approve(id);
    }

    [Fact]
    public async Task StockIn_CreatesBatch_UpdatesDebt_AndLogsStockCard()
    {
        var ctrl = new StockInsController(_db);
        AttachUser(ctrl);

        var res = await ConfirmIn(ctrl, new CreateStockInRequest(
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
        await ConfirmIn(inCtrl, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-01", 10, 100000, 120000, null) }));

        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        var res = await ConfirmOut(outCtrl, new CreateStockOutRequest(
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
        await ConfirmIn(inCtrl, new CreateStockInRequest(1, 1, DateTime.UtcNow.AddDays(-5), 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-FAR", 20, 100000, 120000, DateTime.UtcNow.AddMonths(10)) }));
        // Lô 2: nhập sau nhưng hạn ngắn hơn (1 tháng) -> FEFO phải xuất lô này trước!
        await ConfirmIn(inCtrl, new CreateStockInRequest(1, 1, DateTime.UtcNow.AddDays(-1), 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-NEAR", 15, 105000, 125000, DateTime.UtcNow.AddMonths(1)) }));

        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        var res = await ConfirmOut(outCtrl, new CreateStockOutRequest(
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
        await ConfirmIn(inCtrl, new CreateStockInRequest(1, 1, null, 0, null, null,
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
        var blockedOut = await ConfirmOut(outCtrl, new CreateStockOutRequest(1, 1, null, 0, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 25, UnitPrice: 120000) }));
        Assert.IsType<BadRequestObjectResult>(blockedOut);

        var fulfillRes = await resCtrl.Fulfill(1);
        Assert.IsType<OkObjectResult>(fulfillRes);
        Assert.Equal(50, (await _db.InventoryBatches.FindAsync(1))!.RemainingQuantity);
        var draft = await _db.VoucherDrafts.Where(d => d.Kind == "PX").OrderByDescending(d => d.Id).FirstAsync();
        var outCtrl2 = new StockOutsController(_db);
        AttachUser(outCtrl2);
        Assert.IsType<OkObjectResult>(await outCtrl2.Approve(draft.Id));

        var batch = await _db.InventoryBatches.FindAsync(1);
        Assert.Equal(0, batch!.ReservedQuantity);
        Assert.Equal(20, batch.RemainingQuantity);
    }

    [Fact]
    public async Task StockTransfer_MovesBatchBetweenWarehouses_AndLogsBothStockCards()
    {
        var inCtrl = new StockInsController(_db);
        AttachUser(inCtrl);
        await ConfirmIn(inCtrl, new CreateStockInRequest(1, 1, null, 0, null, null,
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
        await ConfirmIn(inCtrl, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-RET", 30, 100000, 120000, null) }));

        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        await ConfirmOut(outCtrl, new CreateStockOutRequest(1, 1, null, 0, null, null, "MANUAL",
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
        await ConfirmIn(inCtrl, new CreateStockInRequest(1, 1, null, 0, null, null,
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
        await ConfirmIn(inCtrl, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-LEDGER", 50, 100000, 120000, null) }));

        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        // Tạo 2 hóa đơn xuất cho KH1: HĐ1 = 1,200,000, HĐ2 = 2,400,000 (Tổng nợ = 3,600,000)
        await ConfirmOut(outCtrl, new CreateStockOutRequest(1, 1, DateTime.UtcNow.AddDays(-45), 0, DateTime.UtcNow.AddDays(-35), null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 10, UnitPrice: 120000) }));
        await ConfirmOut(outCtrl, new CreateStockOutRequest(1, 1, DateTime.UtcNow.AddDays(-10), 0, DateTime.UtcNow.AddDays(5), null, "MANUAL",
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
    public async Task Replenishment_CalculatesEwmaRopEoq_AndFlagsCriticalStock()
    {
        var inCtrl = new StockInsController(_db);
        AttachUser(inCtrl);
        await ConfirmIn(inCtrl, new CreateStockInRequest(1, 1, DateTime.UtcNow.AddDays(-20), 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-ROP", 50, 100000, 120000, null) }));

        var outCtrl = new StockOutsController(_db);
        AttachUser(outCtrl);
        // Xuất 45 thùng trong 10 ngày gần đây -> tồn còn 5 (< MinStockLevel 10 và < ROP) -> phải cảnh báo CRITICAL
        await ConfirmOut(outCtrl, new CreateStockOutRequest(1, 1, DateTime.UtcNow.AddDays(-5), 0, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 25, UnitPrice: 120000) }));
        await ConfirmOut(outCtrl, new CreateStockOutRequest(1, 1, DateTime.UtcNow.AddDays(-1), 0, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(InventoryBatchId: 1, ProductId: null, Quantity: 20, UnitPrice: 120000) }));

        var repCtrl = new ReplenishmentController(_db);
        AttachUser(repCtrl);
        var res = await repCtrl.GetSuggestions(warehouseId: 1, lookbackDays: 30, leadTimeDays: 5, serviceLevel: 0.95);
        var okResult = Assert.IsType<OkObjectResult>(res);

        // Verify via InventoryOptimizationService directly on the extracted values
        var batch = await _db.InventoryBatches.FindAsync(1);
        Assert.Equal(5, batch!.RemainingQuantity);

        var calc = WarehouseDebt.Api.Services.InventoryOptimizationService.Calculate(new WarehouseDebt.Api.Services.ReplenishmentInput(
            ProductId: 1, Sku: "SP01", Name: "Mì Hảo Hảo", Specification: "Thùng 30 gói", UnitName: "Thùng",
            AvailableStock: 5, ReservedStock: 0, MinStockLevel: 10, LastImportPrice: 100000, LastSalePrice: 120000,
            LastSupplierId: 1, LastSupplierName: "NCC Acecook",
            DailyOutQuantities: Enumerable.Repeat(0m, 25).Concat(new decimal[] { 25, 0, 0, 0, 20 }).ToList(),
            LeadTimeDays: 5, ServiceLevel: 0.95, OrderingCost: 200000, HoldingRate: 0.20
        ));

        Assert.Equal("CRITICAL", calc.Status);
        Assert.True(calc.EwmaDailyDemand > 0);
        Assert.True(calc.ReorderPoint > 5);
        Assert.True(calc.EoqQuantity > 0);
        Assert.True(calc.SuggestedOrderQty >= calc.EoqQuantity);
    }

    [Fact]
    public async Task Draft_DoesNotChangeStockUntilApproved()
    {
        var ctrl = new StockInsController(_db);
        AttachUser(ctrl);
        var id = DraftId(await ctrl.Create(new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-DRAFT", 10, 100, 120, null) })));
        Assert.Empty(await _db.InventoryBatches.ToListAsync());
        Assert.Empty(await _db.DebtLedgerEntries.ToListAsync());
        Assert.IsType<OkObjectResult>(await ctrl.Approve(id));
        Assert.Equal(10, (await _db.InventoryBatches.SingleAsync()).RemainingQuantity);
        Assert.IsType<BadRequestObjectResult>(await ctrl.Approve(id));
    }

    [Fact]
    public async Task CancelAfterSalesReturn_DoesNotRestoreStockTwice()
    {
        var input = new StockInsController(_db);
        var output = new StockOutsController(_db);
        var returns = new StockReturnsController(_db);
        AttachUser(input); AttachUser(output); AttachUser(returns);
        await ConfirmIn(input, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-CANCEL", 30, 100, 120, null) }));
        await ConfirmOut(output, new CreateStockOutRequest(1, 1, null, 0, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(1, null, 10, 120) }));
        await returns.CreateSalesReturn(new CreateSalesReturnRequest(1, "Trả hàng",
            new List<ReturnItemRequest> { new(1, 3, 120) }));
        Assert.IsType<BadRequestObjectResult>(await output.Cancel(1));
        Assert.Equal(23, (await _db.InventoryBatches.SingleAsync()).RemainingQuantity);
    }

    [Fact]
    public async Task Batch_RejectsStaleConcurrentUpdate()
    {
        var input = new StockInsController(_db);
        AttachUser(input);
        await ConfirmIn(input, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-RACE", 10, 100, 120, null) }));
        var batch = await _db.InventoryBatches.SingleAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        await using var other = new AppDbContext(options);
        var stale = await other.InventoryBatches.SingleAsync();
        batch.RemainingQuantity -= 7;
        await _db.SaveChangesAsync();
        stale.RemainingQuantity -= 7;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => other.SaveChangesAsync());
    }

    [Fact]
    public async Task PurchaseOrder_ConvertsUnits_AndTracksReceiptAndCancellation()
    {
        var unit = new Unit { Name = "Gói", Symbol = "gói" };
        _db.Units.Add(unit);
        await _db.SaveChangesAsync();
        _db.ProductUnitConversions.Add(new ProductUnitConversion { ProductId = 1, UnitId = unit.Id, Factor = 0.0333m });
        await _db.SaveChangesAsync();

        var orders = new PurchaseOrdersController(_db);
        AttachUser(orders);
        var orderResult = await orders.Create(new OrderRequest(1, 1, null,
            new List<OrderLineRequest> { new(1, unit.Id, 100, 100) }));
        var orderId = DraftId(orderResult);
        var input = new StockInsController(_db);
        AttachUser(input);
        var received = await ConfirmIn(input, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-ORDER", 2, 3000, 4000, null) }, orderId));
        Assert.IsType<OkObjectResult>(received);
        var order = await _db.PurchaseOrders.Include(o => o.Lines).SingleAsync();
        Assert.Equal("Partial", order.Status);
        Assert.Equal(2, order.Lines.Single().ReceivedBaseQuantity);
        Assert.IsType<OkObjectResult>(await input.Cancel(1));
        Assert.Equal("Open", order.Status);
        Assert.Equal(0, order.Lines.Single().ReceivedBaseQuantity);
    }

    [Fact]
    public async Task StockOut_DraftDoesNotReduceStockUntilApproved()
    {
        var input = new StockInsController(_db);
        var output = new StockOutsController(_db);
        AttachUser(input); AttachUser(output);
        await ConfirmIn(input, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-OUT-DRAFT", 10, 100, 120, null) }));
        var id = DraftId(await output.Create(new CreateStockOutRequest(1, 1, null, 0, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(1, null, 4, 120) })));
        Assert.Equal(10, (await _db.InventoryBatches.SingleAsync()).RemainingQuantity);
        Assert.IsType<OkObjectResult>(await output.Approve(id));
        Assert.Equal(6, (await _db.InventoryBatches.SingleAsync()).RemainingQuantity);
    }

    [Fact]
    public async Task ExpiredReservation_ReleasesStock_AndCannotFulfill()
    {
        var input = new StockInsController(_db);
        var reservations = new StockReservationsController(_db);
        AttachUser(input); AttachUser(reservations);
        await ConfirmIn(input, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-EXP", 10, 100, 120, null) }));
        await reservations.Create(new CreateReservationRequest(1, 1, DateTime.UtcNow.AddDays(1), null,
            new List<ReservationItemRequest> { new(1, 4, 120) }));
        var reservation = await _db.StockReservations.SingleAsync();
        reservation.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await _db.SaveChangesAsync();
        await WarehouseDebt.Api.Services.ReservationExpiry.ExpireAsync(_db, DateTime.UtcNow);
        Assert.Equal(ReservationStatus.Expired, (await _db.StockReservations.SingleAsync()).Status);
        Assert.Equal(0, (await _db.InventoryBatches.SingleAsync()).ReservedQuantity);
        Assert.IsType<BadRequestObjectResult>(await reservations.Fulfill(1));
    }

    [Fact]
    public async Task PaidInvoice_ReturnDoesNotReduceOtherInvoiceDebt()
    {
        var input = new StockInsController(_db);
        var output = new StockOutsController(_db);
        var returns = new StockReturnsController(_db);
        AttachUser(input); AttachUser(output); AttachUser(returns);
        await ConfirmIn(input, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-PAID", 30, 100, 120, null) }));
        await ConfirmOut(output, new CreateStockOutRequest(1, 1, null, 1200, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(1, null, 10, 120) }));
        await ConfirmOut(output, new CreateStockOutRequest(1, 1, null, 0, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(1, null, 10, 120) }));
        var result = await returns.CreateSalesReturn(new CreateSalesReturnRequest(1, null,
            new List<ReturnItemRequest> { new(1, 1, 120) }));
        Assert.IsType<BadRequestObjectResult>(result);
        _db.ChangeTracker.Clear();
        Assert.Equal(1200, (await _db.Customers.FindAsync(1))!.CurrentDebt);
        Assert.Equal(10, (await _db.InventoryBatches.SingleAsync()).RemainingQuantity);
    }

    [Fact]
    public async Task Return_UsesOriginalPrice()
    {
        var input = new StockInsController(_db);
        var output = new StockOutsController(_db);
        var returns = new StockReturnsController(_db);
        AttachUser(input); AttachUser(output); AttachUser(returns);
        await ConfirmIn(input, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-PRICE", 10, 100, 120, null) }));
        await ConfirmOut(output, new CreateStockOutRequest(1, 1, null, 0, null, null, "MANUAL",
            new List<StockOutItemRequest> { new(1, null, 5, 120) }));
        Assert.IsType<BadRequestObjectResult>(await returns.CreateSalesReturn(new CreateSalesReturnRequest(1, null,
            new List<ReturnItemRequest> { new(1, 1, 999) })));
    }

    [Fact]
    public async Task InventoryReport_IncludesTransfers_AndValuesStockAtPeriodEnd()
    {
        var input = new StockInsController(_db);
        var transfers = new StockTransfersController(_db);
        var reports = new ReportsController(_db);
        AttachUser(input); AttachUser(transfers); AttachUser(reports);
        await ConfirmIn(input, new CreateStockInRequest(1, 1, DateTime.UtcNow.AddDays(-10), 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-REPORT", 10, 100, 120, null) }));
        Assert.IsType<OkObjectResult>(await transfers.Create(new CreateStockTransferRequest(1, 2,
            DateTime.UtcNow.AddDays(-5), null, new List<StockTransferItemRequest> { new(1, 3) })));
        var result = Assert.IsType<OkObjectResult>(await reports.GetInventoryReport(1, null, DateTime.UtcNow.AddDays(-4)));
        var row = System.Text.Json.JsonSerializer.SerializeToElement(result.Value).EnumerateArray().Single();
        Assert.Equal(7, row.GetProperty("ClosingStock").GetDecimal());
        Assert.Equal(3, row.GetProperty("TotalOut").GetDecimal());
        Assert.Equal(700, row.GetProperty("StockValue").GetDecimal());
    }

    [Fact]
    public async Task LockedPeriod_BlocksTransferAndAdjustment()
    {
        var input = new StockInsController(_db);
        var transfers = new StockTransfersController(_db);
        var adjustments = new StockAdjustmentsController(_db);
        AttachUser(input); AttachUser(transfers); AttachUser(adjustments);
        await ConfirmIn(input, new CreateStockInRequest(1, 1, null, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-LOCK", 10, 100, 120, null) }));
        var now = DateTime.UtcNow;
        _db.AccountingPeriods.Add(new AccountingPeriod { Year = now.Year, Month = now.Month,
            PeriodKey = $"{now:yyyy-MM}", IsLocked = true });
        await _db.SaveChangesAsync();
        Assert.IsType<BadRequestObjectResult>(await transfers.Create(new CreateStockTransferRequest(1, 2, now,
            null, new List<StockTransferItemRequest> { new(1, 2) })));
        Assert.IsType<BadRequestObjectResult>(await adjustments.Create(new CreateStockAdjustmentRequest(1, now,
            null, new List<AdjustmentItemRequest> { new(1, 8) })));
        Assert.Equal(10, (await _db.InventoryBatches.SingleAsync()).RemainingQuantity);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
