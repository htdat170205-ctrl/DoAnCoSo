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

namespace WarehouseDebt.Tests;

public class StockAdjustmentWorkflowTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public StockAdjustmentWorkflowTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        _db.Users.AddRange(
            new User { Username = "admin", PasswordHash = "hash", FullName = "Admin", Role = UserRoles.Admin },
            new User { Username = "thukho", PasswordHash = "hash", FullName = "Thủ kho", Role = UserRoles.Warehouse }
        );
        _db.Warehouses.Add(new Warehouse { Code = "KHO-1", Name = "Kho chính" });
        _db.Categories.Add(new Category { Name = "Thực phẩm" });
        _db.Units.Add(new Unit { Name = "Thùng", Symbol = "thùng" });
        _db.Suppliers.Add(new Supplier { Code = "NCC1", Name = "NCC Test" });
        _db.Customers.Add(new Customer { Code = "KH1", Name = "KH Test" });
        _db.SaveChanges();

        _db.Products.Add(new Product { Sku = "SP01", Name = "Mì gói", CategoryId = 1, UnitId = 1 });
        _db.SaveChanges();

        _db.InventoryBatches.Add(new InventoryBatch
        {
            ProductId = 1,
            WarehouseId = 1,
            BatchCode = "LO-KK-01",
            Barcode = "BC-KK-01",
            InitialQuantity = 50,
            RemainingQuantity = 50,
            ImportPrice = 100_000,
            SalePrice = 120_000
        });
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

    [Fact]
    public async Task Adjustment_RequiresReason_StaysPendingUntilApproved_AndBlocksDoubleApprove()
    {
        var ctrl = new StockAdjustmentsController(_db, NullLogger<StockAdjustmentsController>.Instance);
        AttachUser(ctrl, 2, UserRoles.Warehouse);

        // Missing reason -> 400
        Assert.IsType<BadRequestObjectResult>(await ctrl.Create(new CreateStockAdjustmentRequest(
            1, null, "   ", new List<AdjustmentItemRequest> { new(1, 45) })));

        // Valid create -> Pending, stock & stock card unchanged
        var adjId = GetId(await ctrl.Create(new CreateStockAdjustmentRequest(
            1, null, "Kiểm kê cuối tháng phát hiện thiếu 5 thùng", new List<AdjustmentItemRequest> { new(1, 45) })));

        var pending = await _db.StockAdjustments.Include(a => a.Details).SingleAsync(a => a.Id == adjId);
        Assert.Equal(StockAdjustmentStatus.Pending, pending.Status);
        Assert.Equal(50, (await _db.InventoryBatches.FindAsync(1))!.RemainingQuantity);
        Assert.Empty(await _db.StockCardEntries.ToListAsync());

        // Admin approves -> stock updates to 45, stock card logged, audit logged
        AttachUser(ctrl, 1, UserRoles.Admin);
        Assert.IsType<OkObjectResult>(await ctrl.Approve(adjId));

        Assert.Equal(45, (await _db.InventoryBatches.FindAsync(1))!.RemainingQuantity);
        var card = await _db.StockCardEntries.SingleAsync();
        Assert.Equal(StockCardTransactionTypes.Adjust, card.TransactionType);
        Assert.Equal(-5, card.QuantityChange);
        Assert.Equal(45, card.BalanceAfter);
        Assert.Contains(await _db.AuditLogs.ToListAsync(), a => a.Action == "APPROVE_STOCK_ADJUSTMENT");

        // Double approve blocked
        Assert.IsType<BadRequestObjectResult>(await ctrl.Approve(adjId));
    }

    [Fact]
    public async Task Adjustment_ApproveBlocked_WhenStockChangedSinceCreation()
    {
        var ctrl = new StockAdjustmentsController(_db, NullLogger<StockAdjustmentsController>.Instance);
        AttachUser(ctrl, 2, UserRoles.Warehouse);

        // Snapshot at creation: SystemQuantity = 50, ActualQuantity = 48
        var adjId = GetId(await ctrl.Create(new CreateStockAdjustmentRequest(
            1, null, "Kiểm kê định kỳ", new List<AdjustmentItemRequest> { new(1, 48) })));

        // Meanwhile, batch stock changes (e.g., an export reduced it from 50 to 40)
        var batch = await _db.InventoryBatches.FindAsync(1);
        batch!.RemainingQuantity = 40;
        await _db.SaveChangesAsync();

        // Admin tries to approve -> MUST be rejected with request to recount!
        AttachUser(ctrl, 1, UserRoles.Admin);
        var res = Assert.IsType<BadRequestObjectResult>(await ctrl.Approve(adjId));
        Assert.Contains("kiểm kê lại", res.Value!.ToString()!, StringComparison.OrdinalIgnoreCase);

        // Batch stays 40, adjustment stays Pending, no stock card entry written
        Assert.Equal(40, (await _db.InventoryBatches.FindAsync(1))!.RemainingQuantity);
        Assert.Equal(StockAdjustmentStatus.Pending, (await _db.StockAdjustments.FindAsync(adjId))!.Status);
        Assert.Empty(await _db.StockCardEntries.ToListAsync());
    }

    [Fact]
    public async Task Adjustment_RejectRequiresReason_AndLogsAudit()
    {
        var ctrl = new StockAdjustmentsController(_db, NullLogger<StockAdjustmentsController>.Instance);
        AttachUser(ctrl, 2, UserRoles.Warehouse);

        var adjId = GetId(await ctrl.Create(new CreateStockAdjustmentRequest(
            1, null, "Hao hụt", new List<AdjustmentItemRequest> { new(1, 47) })));

        AttachUser(ctrl, 1, UserRoles.Admin);
        Assert.IsType<BadRequestObjectResult>(await ctrl.Reject(adjId, new ActionReasonRequest("")));
        Assert.IsType<OkObjectResult>(await ctrl.Reject(adjId, new ActionReasonRequest("Chưa đếm lại khu vực B")));

        var adj = await _db.StockAdjustments.FindAsync(adjId);
        Assert.Equal(StockAdjustmentStatus.Rejected, adj!.Status);
        Assert.Equal("Chưa đếm lại khu vực B", adj.RejectionReason);
        Assert.Equal(50, (await _db.InventoryBatches.FindAsync(1))!.RemainingQuantity);
        Assert.Contains(await _db.AuditLogs.ToListAsync(), a => a.Action == "REJECT_STOCK_ADJUSTMENT" && a.Details!.Contains("khu vực B"));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
