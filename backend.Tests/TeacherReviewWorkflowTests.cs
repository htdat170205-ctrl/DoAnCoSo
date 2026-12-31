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

public class TeacherReviewWorkflowTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public TeacherReviewWorkflowTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        _db.Users.Add(new User { Username = "admin", PasswordHash = "hash", FullName = "Admin", Role = UserRoles.Admin });
        _db.Warehouses.AddRange(
            new Warehouse { Code = "KHO-HN", Name = "Kho Tổng Hà Nội" },
            new Warehouse { Code = "KHO-HCM", Name = "Kho Chi Nhánh TP.HCM" }
        );
        _db.Categories.AddRange(
            new Category { Name = "Thực phẩm đóng gói", RequiresExpiryDate = true },
            new Category { Name = "Văn phòng phẩm", RequiresExpiryDate = false }
        );
        _db.Units.Add(new Unit { Name = "Thùng", Symbol = "thùng" });
        _db.Suppliers.Add(new Supplier { Code = "NCC1", Name = "Acecook" });
        _db.Customers.Add(new Customer { Code = "KH1", Name = "Siêu thị ABC", DebtLimit = 100_000_000 });
        _db.SaveChanges();

        _db.Products.AddRange(
            new Product { Sku = "SP001", Name = "Mì Hảo Hảo", CategoryId = 1, UnitId = 1 },
            new Product { Sku = "SP002", Name = "Mì Omachi", CategoryId = 1, UnitId = 1 },
            new Product { Sku = "SP010", Name = "Giấy A4", CategoryId = 2, UnitId = 1 }
        );
        _db.SaveChanges();
    }

    private static void AttachAdmin(ControllerBase controller)
    {
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, UserRoles.Admin) };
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

    [Fact]
    public async Task Check1_SameBarcodeAllowedAcrossWarehousesForSameProduct_BlockedImmediatelyForDifferentProduct()
    {
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        AttachAdmin(inCtrl);

        var exp = DateTime.UtcNow.AddMonths(6);
        var mfg = DateTime.UtcNow.AddDays(-10);

        // Import same barcode "BC-SHARED-001" for SP001 into Hà Nội (50) and TP.HCM (30)
        var hnDraftId = GetId(await inCtrl.Create(new CreateStockInRequest(
            WarehouseId: 1, SupplierId: 1, ImportDate: DateTime.UtcNow, PaidAmount: 0, DueDate: null, Note: "Nhập HN",
            Details: new List<StockInItemRequest> { new(1, "BC-SHARED-001", 50, 100_000, 120_000, exp, mfg) })));

        var hcmDraftId = GetId(await inCtrl.Create(new CreateStockInRequest(
            WarehouseId: 2, SupplierId: 1, ImportDate: DateTime.UtcNow, PaidAmount: 0, DueDate: null, Note: "Nhập HCM",
            Details: new List<StockInItemRequest> { new(1, "BC-SHARED-001", 30, 100_000, 120_000, exp, mfg) })));

        // Different product (SP002) using same barcode while first is still Pending -> blocked IMMEDIATELY on Create!
        var conflictPending = Assert.IsType<BadRequestObjectResult>(await inCtrl.Create(new CreateStockInRequest(
            WarehouseId: 2, SupplierId: 1, ImportDate: DateTime.UtcNow, PaidAmount: 0, DueDate: null, Note: "Trùng SP khác",
            Details: new List<StockInItemRequest> { new(2, "BC-SHARED-001", 10, 100_000, 120_000, exp, mfg) })));
        Assert.Contains("sản phẩm khác", conflictPending.Value!.ToString()!);

        // Both HN and HCM drafts approve cleanly with exact per-warehouse stock
        Assert.IsType<OkObjectResult>(await inCtrl.Approve(hnDraftId));
        Assert.IsType<OkObjectResult>(await inCtrl.Approve(hcmDraftId));

        var hnQty = await _db.InventoryBatches.Where(b => b.WarehouseId == 1 && b.ProductId == 1).SumAsync(b => b.RemainingQuantity);
        var hcmQty = await _db.InventoryBatches.Where(b => b.WarehouseId == 2 && b.ProductId == 1).SumAsync(b => b.RemainingQuantity);
        Assert.Equal(50, hnQty);
        Assert.Equal(30, hcmQty);

        // Different product using same barcode after approval -> blocked IMMEDIATELY on Create!
        var conflictApproved = Assert.IsType<BadRequestObjectResult>(await inCtrl.Create(new CreateStockInRequest(
            WarehouseId: 1, SupplierId: 1, ImportDate: DateTime.UtcNow, PaidAmount: 0, DueDate: null, Note: "Trùng đã duyệt",
            Details: new List<StockInItemRequest> { new(2, "BC-SHARED-001", 10, 100_000, 120_000, exp, mfg) })));
        Assert.Contains("sản phẩm khác", conflictApproved.Value!.ToString()!);
    }

    [Fact]
    public async Task Check2_ExpiryRequiredByCategory_BlocksMissingExpiryOnFood_AllowsBlankOnStationery()
    {
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        AttachAdmin(inCtrl);

        // SP001 (Thực phẩm, RequiresExpiryDate = true) without expiry -> blocked immediately on Create
        var blocked = Assert.IsType<BadRequestObjectResult>(await inCtrl.Create(new CreateStockInRequest(
            WarehouseId: 1, SupplierId: 1, ImportDate: DateTime.UtcNow, PaidAmount: 0, DueDate: null, Note: null,
            Details: new List<StockInItemRequest> { new(1, "BC-NO-EXP", 10, 100_000, 120_000, ExpiryDate: null) })));
        Assert.Contains("bắt buộc phải nhập hạn sử dụng", blocked.Value!.ToString()!);

        // SP010 (Văn phòng phẩm, RequiresExpiryDate = false) without expiry -> succeeds!
        var okDraft = GetId(await inCtrl.Create(new CreateStockInRequest(
            WarehouseId: 1, SupplierId: 1, ImportDate: DateTime.UtcNow, PaidAmount: 0, DueDate: null, Note: null,
            Details: new List<StockInItemRequest> { new(3, "BC-PAPER-1", 20, 50_000, 70_000, ExpiryDate: null) })));
        Assert.IsType<OkObjectResult>(await inCtrl.Approve(okDraft));

        // ExpiryDate <= ManufactureDate -> blocked immediately
        var now = DateTime.UtcNow;
        var invalidRange = Assert.IsType<BadRequestObjectResult>(await inCtrl.Create(new CreateStockInRequest(
            WarehouseId: 1, SupplierId: 1, ImportDate: now, PaidAmount: 0, DueDate: null, Note: null,
            Details: new List<StockInItemRequest> { new(1, "BC-BAD-DATE", 5, 100_000, 120_000, ExpiryDate: now.AddDays(5), ManufactureDate: now.AddDays(10)) })));
        Assert.Contains("sau ngày sản xuất", invalidRange.Value!.ToString()!);
    }

    [Fact]
    public async Task Check3_ShelfLifePercentCalculation_NearExpiryThreshold_AndTransferPreservesManufactureDate()
    {
        var now = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc);

        // 10-day shelf life, 2 days left -> 20% -> NOT near expiry (< 10%)
        var pctShort = ShelfLifeHelper.CalculateRemainingLifePercent(now.AddDays(-8), now.AddDays(2), now);
        Assert.Equal(20.0, pctShort);
        Assert.False(ShelfLifeHelper.IsNearExpiry(now.AddDays(-8), now.AddDays(2), now));

        // 365-day shelf life, 2 days left -> 0.5% -> IS near expiry (< 10%)
        var pctLong = ShelfLifeHelper.CalculateRemainingLifePercent(now.AddDays(-363), now.AddDays(2), now);
        Assert.Equal(0.5, pctLong);
        Assert.True(ShelfLifeHelper.IsNearExpiry(now.AddDays(-363), now.AddDays(2), now));

        // Import batch with ManufactureDate and transfer to Warehouse 2 -> destination batch keeps ManufactureDate
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        var trfCtrl = new StockTransfersController(_db, NullLogger<StockTransfersController>.Instance);
        AttachAdmin(inCtrl); AttachAdmin(trfCtrl);

        var mfg = DateTime.UtcNow.AddDays(-15);
        var exp = DateTime.UtcNow.AddDays(180);
        var inDraftId = GetId(await inCtrl.Create(new CreateStockInRequest(
            1, 1, DateTime.UtcNow, 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-MFG-1", 40, 100_000, 120_000, exp, mfg) })));
        Assert.IsType<OkObjectResult>(await inCtrl.Approve(inDraftId));

        var srcBatch = await _db.InventoryBatches.SingleAsync();
        Assert.Equal(mfg, srcBatch.ManufactureDate);

        var trfId = GetId(await trfCtrl.Create(new CreateStockTransferRequest(
            1, 2, null, "Chuyển kho giữ NSX", new List<StockTransferItemRequest> { new(srcBatch.Id, 10) })));
        Assert.IsType<OkObjectResult>(await trfCtrl.Receive(trfId));

        var dstBatch = await _db.InventoryBatches.SingleAsync(b => b.WarehouseId == 2);
        Assert.Equal(mfg, dstBatch.ManufactureDate);
        Assert.Equal(exp, dstBatch.ExpiryDate);
    }

    [Fact]
    public async Task Check4_PendingStockOutDraft_PreviewsExactFefoBatchAllocations()
    {
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        var outCtrl = new StockOutsController(_db, NullLogger<StockOutsController>.Instance);
        var draftCtrl = new VoucherDraftsController(_db);
        AttachAdmin(inCtrl); AttachAdmin(outCtrl); AttachAdmin(draftCtrl);

        var mfgA = DateTime.UtcNow.AddDays(-20);
        var expA = DateTime.UtcNow.AddDays(10); // Lot A: 15 units, expiring sooner
        var mfgB = DateTime.UtcNow.AddDays(-5);
        var expB = DateTime.UtcNow.AddDays(120); // Lot B: 30 units, expiring later

        var dA = GetId(await inCtrl.Create(new CreateStockInRequest(
            1, 1, DateTime.UtcNow.AddDays(-5), 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-LOT-A", 15, 100_000, 120_000, expA, mfgA) })));
        Assert.IsType<OkObjectResult>(await inCtrl.Approve(dA));

        var dB = GetId(await inCtrl.Create(new CreateStockInRequest(
            1, 1, DateTime.UtcNow.AddDays(-2), 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-LOT-B", 30, 100_000, 120_000, expB, mfgB) })));
        Assert.IsType<OkObjectResult>(await inCtrl.Approve(dB));

        // Create pending FEFO StockOut for 20 units -> should preview Lot A = 15, Lot B = 5
        Assert.IsType<OkObjectResult>(await outCtrl.Create(new CreateStockOutRequest(
            WarehouseId: 1, CustomerId: 1, ExportDate: DateTime.UtcNow, PaidAmount: 0, DueDate: null, Note: "Xuất 20",
            ExportMode: "FEFO",
            Details: new List<StockOutItemRequest> { new(InventoryBatchId: null, ProductId: 1, Quantity: 20, UnitPrice: null) })));

        var pendingRes = Assert.IsType<OkObjectResult>(await draftCtrl.GetPending("PX"));
        var json = JsonSerializer.Serialize(pendingRes.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var doc = JsonDocument.Parse(json);
        var planned = doc.RootElement[0].GetProperty("plannedAllocations");
        Assert.Equal(2, planned.GetArrayLength());

        Assert.Equal("BC-LOT-A", planned[0].GetProperty("barcode").GetString());
        Assert.Equal(15m, planned[0].GetProperty("quantity").GetDecimal());
        Assert.Equal("Mì Hảo Hảo", planned[0].GetProperty("productName").GetString());

        Assert.Equal("BC-LOT-B", planned[1].GetProperty("barcode").GetString());
        Assert.Equal(5m, planned[1].GetProperty("quantity").GetDecimal());
    }

    [Fact]
    public async Task Group1_ConcurrentPendingStockOutDrafts_ShowPendingConflictWarning()
    {
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        var outCtrl = new StockOutsController(_db, NullLogger<StockOutsController>.Instance);
        var draftCtrl = new VoucherDraftsController(_db);
        AttachAdmin(inCtrl); AttachAdmin(outCtrl); AttachAdmin(draftCtrl);

        // Seed 25 units available in Warehouse 1
        var dIn = GetId(await inCtrl.Create(new CreateStockInRequest(
            1, 1, DateTime.UtcNow.AddDays(-2), 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-CONFLICT", 25, 100_000, 120_000, DateTime.UtcNow.AddDays(90), DateTime.UtcNow.AddDays(-5)) })));
        Assert.IsType<OkObjectResult>(await inCtrl.Approve(dIn));

        // Draft 1 wants 15 (individually OK <= 25), Draft 2 wants 20 (individually OK <= 25), combined = 35 > 25
        Assert.IsType<OkObjectResult>(await outCtrl.Create(new CreateStockOutRequest(
            1, 1, DateTime.UtcNow, 0, null, "Phiếu 1", "FEFO",
            new List<StockOutItemRequest> { new(null, 1, 15, null) })));
        Assert.IsType<OkObjectResult>(await outCtrl.Create(new CreateStockOutRequest(
            1, 1, DateTime.UtcNow, 0, null, "Phiếu 2", "FEFO",
            new List<StockOutItemRequest> { new(null, 1, 20, null) })));

        var pendingRes = Assert.IsType<OkObjectResult>(await draftCtrl.GetPending("PX"));
        var json = JsonSerializer.Serialize(pendingRes.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(2, doc.RootElement.GetArrayLength());

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            Assert.Equal(JsonValueKind.Null, item.GetProperty("allocationWarning").ValueKind);
            var conflict = item.GetProperty("pendingConflictWarning").GetString();
            Assert.False(string.IsNullOrWhiteSpace(conflict));
            Assert.Contains("35", conflict);
            Assert.Contains("25", conflict);
        }
    }

    [Fact]
    public async Task Group1_SingleStockInVoucher_AllowsMultipleLotsOfSameProductWithDifferentBarcodesAndExpiries()
    {
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        AttachAdmin(inCtrl);

        var exp1 = DateTime.UtcNow.AddDays(30);
        var exp2 = DateTime.UtcNow.AddDays(120);
        var draftId = GetId(await inCtrl.Create(new CreateStockInRequest(
            WarehouseId: 1, SupplierId: 1, ImportDate: DateTime.UtcNow, PaidAmount: 0, DueDate: null, Note: "Nhập 2 lô cùng SP",
            Details: new List<StockInItemRequest>
            {
                new(1, "BC-MULTI-L1", 10, 95_000, 120_000, exp1, DateTime.UtcNow.AddDays(-10)),
                new(1, "BC-MULTI-L2", 20, 98_000, 125_000, exp2, DateTime.UtcNow.AddDays(-2))
            })));

        Assert.IsType<OkObjectResult>(await inCtrl.Approve(draftId));

        var batches = await _db.InventoryBatches.Where(b => b.ProductId == 1).OrderBy(b => b.ExpiryDate).ToListAsync();
        Assert.Equal(2, batches.Count);
        Assert.Equal("BC-MULTI-L1", batches[0].Barcode);
        Assert.Equal(10m, batches[0].RemainingQuantity);
        Assert.Equal("BC-MULTI-L2", batches[1].Barcode);
        Assert.Equal(20m, batches[1].RemainingQuantity);
    }

    [Fact]
    public async Task Group1_DbSeeder_SeedsAdmin2IdempotentlyOnExistingDatabase()
    {
        // Existing test DB already has 1 admin user and no admin2
        Assert.False(await _db.Users.AnyAsync(u => u.Username == "admin2"));

        await DbSeeder.SeedAsync(_db);
        Assert.Equal(1, await _db.Users.CountAsync(u => u.Username == "admin2"));
        var admin2 = await _db.Users.SingleAsync(u => u.Username == "admin2");
        Assert.Equal(UserRoles.Admin, admin2.Role);
        Assert.True(admin2.IsActive);

        // Calling SeedAsync again must remain idempotent
        await DbSeeder.SeedAsync(_db);
        Assert.Equal(1, await _db.Users.CountAsync(u => u.Username == "admin2"));
    }

    [Fact]
    public async Task FreshDatabase_DbSeeder_PopulatesCompleteConsistentDemoData()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opts = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        using var freshDb = new AppDbContext(opts);
        freshDb.Database.EnsureCreated();

        await DbSeeder.SeedAsync(freshDb);

        Assert.Equal(4, await freshDb.Users.CountAsync());
        Assert.Equal(3, await freshDb.Warehouses.CountAsync());
        Assert.Equal(10, await freshDb.Products.CountAsync());
        Assert.Equal(3, await freshDb.ProductUnitConversions.CountAsync());
        Assert.Equal(2, await freshDb.PurchaseOrders.CountAsync());
        Assert.Equal(2, await freshDb.StockTransfers.CountAsync());
        Assert.Equal(2, await freshDb.StockAdjustments.CountAsync());
        Assert.Equal(1, await freshDb.StockReservations.CountAsync());

        // Shared barcode exists across Hanoi and HCM warehouses
        var sharedBarcodes = await freshDb.InventoryBatches
            .Where(b => b.Barcode == "8934563138165-L1")
            .Select(b => b.WarehouseId)
            .Distinct()
            .ToListAsync();
        Assert.Equal(2, sharedBarcodes.Count);

        // Near-expiry (< 10%) batches & 20% batch exist with ManufactureDate
        var now = DateTime.UtcNow;
        var allBatches = await freshDb.InventoryBatches.ToListAsync();
        var nearExpiry = allBatches.Where(b => b.RemainingQuantity > 0 && ShelfLifeHelper.IsNearExpiry(b.ManufactureDate, b.ExpiryDate, now)).ToList();
        Assert.True(nearExpiry.Count >= 2);
        var vm2 = allBatches.Single(b => b.BatchCode == "LO-VM-002");
        var vm2Pct = ShelfLifeHelper.CalculateRemainingLifePercent(vm2.ManufactureDate, vm2.ExpiryDate, now);
        Assert.NotNull(vm2Pct);
        Assert.InRange(vm2Pct!.Value, 19.0, 21.0);

        // Pending StockOut draft previews exact FEFO split: LO-HH-001 (18) + LO-HH-002 (7)
        var draft = await freshDb.VoucherDrafts.SingleAsync(d => d.Kind == "PX" && d.Status == VoucherDraftStatus.Pending);
        var plan = await StockOutAllocationService.PlanAsync(freshDb, VoucherDraftService.Read<CreateStockOutRequest>(draft), now);
        Assert.Null(plan.Warning);
        Assert.Equal(2, plan.Allocations.Count);
        Assert.Equal("LO-HH-001", plan.Allocations[0].BatchCode);
        Assert.Equal(18m, plan.Allocations[0].Quantity);
        Assert.Equal("LO-HH-002", plan.Allocations[1].BatchCode);
        Assert.Equal(7m, plan.Allocations[1].Quantity);

        // Pending 4-eyes payment exists created by ketoan
        var pendingPay = await freshDb.Payments.Include(p => p.User).SingleAsync(p => p.Status == PaymentStatus.Pending);
        Assert.Equal("ketoan", pendingPay.User.Username);

        // Customer KH01 debt matches unpaid StockOuts exactly
        var kh1 = await freshDb.Customers.SingleAsync(c => c.Code == "KH01");
        var kh1Unpaid = await freshDb.StockOuts
            .Where(s => s.CustomerId == kh1.Id && s.Status == VoucherStatus.Confirmed)
            .SumAsync(s => s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount);
        Assert.Equal(kh1Unpaid, kh1.CurrentDebt);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
