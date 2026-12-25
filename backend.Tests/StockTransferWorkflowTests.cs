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

public class StockTransferWorkflowTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public StockTransferWorkflowTests()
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
        _db.Warehouses.AddRange(
            new Warehouse { Code = "KHO-1", Name = "Kho 1" },
            new Warehouse { Code = "KHO-2", Name = "Kho 2" }
        );
        _db.Categories.Add(new Category { Name = "Thực phẩm" });
        _db.Units.Add(new Unit { Name = "Thùng", Symbol = "thùng" });
        _db.Suppliers.Add(new Supplier { Code = "NCC1", Name = "NCC Test" });
        _db.SaveChanges();

        _db.Products.Add(new Product { Sku = "SP01", Name = "Mì gói", CategoryId = 1, UnitId = 1 });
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

    private static int GetId(IActionResult result)
    {
        var ok = Assert.IsType<OkObjectResult>(result);
        var json = JsonSerializer.Serialize(ok.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return JsonDocument.Parse(json).RootElement.GetProperty("id").GetInt32();
    }

    private async Task SeedStockIn(decimal qty = 30, decimal importPrice = 100_000)
    {
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        AttachUser(inCtrl);
        var draftId = GetId(await inCtrl.Create(new CreateStockInRequest(
            1, 1, DateTime.UtcNow.AddDays(-5), 0, null, null,
            new List<StockInItemRequest> { new(1, "BC-TRF-W", qty, importPrice, 120_000, null) })));
        Assert.IsType<OkObjectResult>(await inCtrl.Approve(draftId));
    }

    [Fact]
    public async Task Transfer_InTransitDeductsSource_ShowsInReport_AndReceiveAddsDestination()
    {
        await SeedStockIn(qty: 30, importPrice: 100_000);

        var trfCtrl = new StockTransfersController(_db, NullLogger<StockTransfersController>.Instance);
        var reportsCtrl = new ReportsController(_db);
        AttachUser(trfCtrl, 2, UserRoles.Warehouse);
        AttachUser(reportsCtrl, 1, UserRoles.Admin);

        // Create transfer of 10 -> InTransit: source = 20, no destination batch yet
        var transferId = GetId(await trfCtrl.Create(new CreateStockTransferRequest(
            1, 2, null, "Chuyển sang kho 2", new List<StockTransferItemRequest> { new(1, 10) })));

        var transfer = await _db.StockTransfers.Include(t => t.Details).SingleAsync(t => t.Id == transferId);
        Assert.Equal(StockTransferStatus.InTransit, transfer.Status);
        Assert.Null(transfer.Details.Single().DestinationBatchId);
        Assert.Single(await _db.InventoryBatches.ToListAsync());
        Assert.Equal(20, (await _db.InventoryBatches.FindAsync(1))!.RemainingQuantity);

        // Inventory report (all warehouses) shows ClosingStock=20 AND InTransitStock=10, InTransitValue=1,000,000
        var repInTransit = Assert.IsType<OkObjectResult>(await reportsCtrl.GetInventoryReport(null, null, null));
        var row1 = JsonSerializer.SerializeToElement(repInTransit.Value).EnumerateArray().Single();
        Assert.Equal(20, row1.GetProperty("ClosingStock").GetDecimal());
        Assert.Equal(10, row1.GetProperty("InTransitStock").GetDecimal());
        Assert.Equal(1_000_000m, row1.GetProperty("InTransitValue").GetDecimal());

        // Receive -> destination batch created with 10, double-receive blocked, cancel blocked
        Assert.IsType<OkObjectResult>(await trfCtrl.Receive(transferId));
        Assert.IsType<BadRequestObjectResult>(await trfCtrl.Receive(transferId));
        Assert.IsType<BadRequestObjectResult>(await trfCtrl.Cancel(transferId, new ActionReasonRequest("Đã nhận rồi")));

        var batches = await _db.InventoryBatches.OrderBy(b => b.Id).ToListAsync();
        Assert.Equal(2, batches.Count);
        Assert.Equal(20, batches[0].RemainingQuantity);
        Assert.Equal(10, batches[1].RemainingQuantity);
        Assert.Equal(2, batches[1].WarehouseId);

        // Inventory report now shows ClosingStock=30, InTransitStock=0, InTransitValue=0
        var repReceived = Assert.IsType<OkObjectResult>(await reportsCtrl.GetInventoryReport(null, null, null));
        var row2 = JsonSerializer.SerializeToElement(repReceived.Value).EnumerateArray().Single();
        Assert.Equal(30, row2.GetProperty("ClosingStock").GetDecimal());
        Assert.Equal(0, row2.GetProperty("InTransitStock").GetDecimal());
        Assert.Equal(0m, row2.GetProperty("InTransitValue").GetDecimal());

        Assert.Contains(await _db.AuditLogs.ToListAsync(), a => a.Action == "RECEIVE_STOCK_TRANSFER");
    }

    [Fact]
    public async Task Transfer_CancelBeforeReceive_RestoresSourceStock_RequiresReason_AndClearsInTransit()
    {
        await SeedStockIn(qty: 30, importPrice: 100_000);

        var trfCtrl = new StockTransfersController(_db, NullLogger<StockTransfersController>.Instance);
        var reportsCtrl = new ReportsController(_db);
        AttachUser(trfCtrl, 1, UserRoles.Admin);
        AttachUser(reportsCtrl, 1, UserRoles.Admin);

        var transferId = GetId(await trfCtrl.Create(new CreateStockTransferRequest(
            1, 2, null, "Chuyển tạm", new List<StockTransferItemRequest> { new(1, 12) })));
        Assert.Equal(18, (await _db.InventoryBatches.FindAsync(1))!.RemainingQuantity);

        // Cancel requires reason
        Assert.IsType<BadRequestObjectResult>(await trfCtrl.Cancel(transferId, new ActionReasonRequest("   ")));
        Assert.IsType<OkObjectResult>(await trfCtrl.Cancel(transferId, new ActionReasonRequest("Xe vận chuyển gặp sự cố, quay đầu")));

        var transfer = await _db.StockTransfers.FindAsync(transferId);
        Assert.Equal(StockTransferStatus.Cancelled, transfer!.Status);
        Assert.Equal("Xe vận chuyển gặp sự cố, quay đầu", transfer.CancellationReason);
        Assert.Equal(30, (await _db.InventoryBatches.FindAsync(1))!.RemainingQuantity);

        // Receive blocked after cancel
        Assert.IsType<BadRequestObjectResult>(await trfCtrl.Receive(transferId));

        // Stock card has TRANSFER_CANCEL restoring +12
        Assert.Contains(await _db.StockCardEntries.ToListAsync(),
            e => e.TransactionType == StockCardTransactionTypes.TransferCancel && e.QuantityChange == 12);

        // Report shows ClosingStock=30 and InTransitStock=0
        var repCancelled = Assert.IsType<OkObjectResult>(await reportsCtrl.GetInventoryReport(null, null, null));
        var row = JsonSerializer.SerializeToElement(repCancelled.Value).EnumerateArray().Single();
        Assert.Equal(30, row.GetProperty("ClosingStock").GetDecimal());
        Assert.Equal(0, row.GetProperty("InTransitStock").GetDecimal());

        Assert.Contains(await _db.AuditLogs.ToListAsync(), a => a.Action == "CANCEL_STOCK_TRANSFER" && a.Details!.Contains("sự cố"));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
