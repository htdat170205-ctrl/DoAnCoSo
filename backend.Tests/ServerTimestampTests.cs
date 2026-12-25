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

internal sealed class FixedTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;
    public FixedTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;
    public override DateTimeOffset GetUtcNow() => _utcNow;
    public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;
}

public class ServerTimestampTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public ServerTimestampTests()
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
            new Warehouse { Code = "KHO-1", Name = "Kho 1" },
            new Warehouse { Code = "KHO-2", Name = "Kho 2" }
        );
        _db.Categories.Add(new Category { Name = "Thực phẩm" });
        _db.Units.Add(new Unit { Name = "Thùng", Symbol = "thùng" });
        _db.SaveChanges();

        _db.Products.Add(new Product { Sku = "SP01", Name = "Mì gói", CategoryId = 1, UnitId = 1 });
        _db.SaveChanges();

        _db.InventoryBatches.Add(new InventoryBatch
        {
            ProductId = 1,
            WarehouseId = 1,
            BatchCode = "LO-TS-01",
            Barcode = "BC-TS-01",
            InitialQuantity = 50,
            RemainingQuantity = 50,
            ImportPrice = 100_000,
            SalePrice = 120_000
        });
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

    [Fact]
    public async Task StockAdjustmentAndTransfer_IgnoreClientDates_AndAlwaysUseServerTime()
    {
        var serverNow = new DateTimeOffset(2026, 12, 25, 13, 30, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(serverNow);
        var fakeClientDate = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // JSON deserialization also ignores client-supplied transferDate / adjustmentDate
        var jsonOpts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var deserializedAdj = JsonSerializer.Deserialize<CreateStockAdjustmentRequest>(
            "{\"warehouseId\":1,\"adjustmentDate\":\"2020-01-01T00:00:00Z\",\"reason\":\"Kiểm kê\",\"details\":[{\"inventoryBatchId\":1,\"actualQuantity\":48}]}",
            jsonOpts);
        Assert.Null(deserializedAdj!.AdjustmentDate);

        var deserializedTrf = JsonSerializer.Deserialize<CreateStockTransferRequest>(
            "{\"sourceWarehouseId\":1,\"destinationWarehouseId\":2,\"transferDate\":\"2020-01-01T00:00:00Z\",\"note\":\"Chuyển\",\"details\":[{\"inventoryBatchId\":1,\"quantity\":5}]}",
            jsonOpts);
        Assert.Null(deserializedTrf!.TransferDate);

        // Even if someone passes a backdated date in C#, server clock wins
        var adjCtrl = new StockAdjustmentsController(_db, NullLogger<StockAdjustmentsController>.Instance, clock);
        AttachAdmin(adjCtrl);
        Assert.IsType<OkObjectResult>(await adjCtrl.Create(new CreateStockAdjustmentRequest(
            1, fakeClientDate, "Kiểm kê server time", new List<AdjustmentItemRequest> { new(1, 48) })));

        var savedAdj = await _db.StockAdjustments.SingleAsync();
        Assert.Equal(serverNow.UtcDateTime, savedAdj.AdjustmentDate);

        var trfCtrl = new StockTransfersController(_db, NullLogger<StockTransfersController>.Instance, clock);
        AttachAdmin(trfCtrl);
        Assert.IsType<OkObjectResult>(await trfCtrl.Create(new CreateStockTransferRequest(
            1, 2, fakeClientDate, "Chuyển server time", new List<StockTransferItemRequest> { new(1, 5) })));

        var savedTrf = await _db.StockTransfers.SingleAsync();
        Assert.Equal(serverNow.UtcDateTime, savedTrf.TransferDate);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
