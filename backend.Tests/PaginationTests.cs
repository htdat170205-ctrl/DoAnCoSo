using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Controllers;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Tests;

public class PaginationTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public PaginationTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        var user = new User { Username = "admin", PasswordHash = "hash", FullName = "Admin", Role = UserRoles.Admin };
        var wh = new Warehouse { Code = "KHO-1", Name = "Kho 1" };
        var cat = new Category { Name = "Thực phẩm" };
        var unit = new Unit { Name = "Thùng", Symbol = "thùng" };
        _db.Users.Add(user);
        _db.Warehouses.Add(wh);
        _db.Categories.Add(cat);
        _db.Units.Add(unit);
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
    public void PaginationHelper_AppliesDefaultsAndCapsAt100()
    {
        Assert.Equal((1, 20), PaginationHelper.Normalize(null, null));
        Assert.Equal((1, 20), PaginationHelper.Normalize(0, -5));
        Assert.Equal((3, 50), PaginationHelper.Normalize(3, 50));
        Assert.Equal((2, 100), PaginationHelper.Normalize(2, 500));
    }

    [Fact]
    public async Task Products_PaginatesAfterFiltering_WithStableSort_AndOptionsReturnsAll()
    {
        for (int i = 1; i <= 25; i++)
        {
            var prod = new Product
            {
                Sku = $"SP{i:D3}",
                Name = i % 2 == 0 ? $"Mì gói số {i}" : $"Nước uống số {i}",
                CategoryId = 1,
                UnitId = 1,
                Specification = "Thùng",
                MinStockLevel = 10
            };
            _db.Products.Add(prod);
            await _db.SaveChangesAsync();

            _db.InventoryBatches.Add(new InventoryBatch
            {
                BatchCode = $"LO-{i:D3}",
                Barcode = $"BC-{i:D3}",
                WarehouseId = 1,
                ProductId = prod.Id,
                ImportPrice = 100,
                SalePrice = 120,
                InitialQuantity = i <= 7 ? 5 : 50,
                RemainingQuantity = i <= 7 ? 5 : 50
            });
        }
        await _db.SaveChangesAsync();

        var ctrl = new ProductsController(_db);

        // Default page=1, pageSize=20
        var page1Obj = Assert.IsType<OkObjectResult>(await ctrl.GetAll(null, null, false));
        var page1Json = JsonSerializer.SerializeToElement(page1Obj.Value);
        Assert.Equal(25, page1Json.GetProperty("TotalCount").GetInt32());
        Assert.Equal(1, page1Json.GetProperty("Page").GetInt32());
        Assert.Equal(20, page1Json.GetProperty("PageSize").GetInt32());
        var page1Ids = page1Json.GetProperty("Items").EnumerateArray().Select(x => x.GetProperty("Id").GetInt32()).ToList();
        Assert.Equal(20, page1Ids.Count);

        var page2Obj = Assert.IsType<OkObjectResult>(await ctrl.GetAll(null, null, false, page: 2, pageSize: 20));
        var page2Json = JsonSerializer.SerializeToElement(page2Obj.Value);
        var page2Ids = page2Json.GetProperty("Items").EnumerateArray().Select(x => x.GetProperty("Id").GetInt32()).ToList();
        Assert.Equal(5, page2Ids.Count);
        Assert.Empty(page1Ids.Intersect(page2Ids));

        // Filter lowStockOnly=true BEFORE pagination (7 items total, pageSize=5 -> page 1 has 5, page 2 has 2)
        var low1Obj = Assert.IsType<OkObjectResult>(await ctrl.GetAll(1, null, true, page: 1, pageSize: 5));
        var low1Json = JsonSerializer.SerializeToElement(low1Obj.Value);
        Assert.Equal(7, low1Json.GetProperty("TotalCount").GetInt32());
        Assert.Equal(5, low1Json.GetProperty("Items").GetArrayLength());

        var low2Obj = Assert.IsType<OkObjectResult>(await ctrl.GetAll(1, null, true, page: 2, pageSize: 5));
        var low2Json = JsonSerializer.SerializeToElement(low2Obj.Value);
        Assert.Equal(7, low2Json.GetProperty("TotalCount").GetInt32());
        Assert.Equal(2, low2Json.GetProperty("Items").GetArrayLength());

        // Search filter applied BEFORE pagination (12 even items match "Mì gói")
        var searchObj = Assert.IsType<OkObjectResult>(await ctrl.GetAll(null, "Mì gói", false, page: 1, pageSize: 5));
        var searchJson = JsonSerializer.SerializeToElement(searchObj.Value);
        Assert.Equal(12, searchJson.GetProperty("TotalCount").GetInt32());
        Assert.Equal(5, searchJson.GetProperty("Items").GetArrayLength());

        // Dropdown /options endpoint returns all 25 products without truncation
        var optObj = Assert.IsType<OkObjectResult>(await ctrl.GetOptions());
        var optJson = JsonSerializer.SerializeToElement(optObj.Value);
        Assert.Equal(25, optJson.GetArrayLength());

        // Report endpoint still returns all 25 products without truncation
        var reportsCtrl = new ReportsController(_db);
        AttachAdmin(reportsCtrl);
        var repObj = Assert.IsType<OkObjectResult>(await reportsCtrl.GetInventoryReport(1, null, null));
        var repJson = JsonSerializer.SerializeToElement(repObj.Value);
        Assert.Equal(25, repJson.GetArrayLength());
    }

    [Fact]
    public async Task Customers_CapsPageSizeAt100_AndOptionsDoesNotLoseData()
    {
        for (int i = 1; i <= 115; i++)
        {
            _db.Customers.Add(new Customer { Code = $"KH{i:D3}", Name = $"Khách hàng {i}" });
        }
        await _db.SaveChangesAsync();

        var ctrl = new CustomersController(_db);
        var res = Assert.IsType<OkObjectResult>(await ctrl.GetAll(null, page: 1, pageSize: 250));
        var json = JsonSerializer.SerializeToElement(res.Value);
        Assert.Equal(115, json.GetProperty("TotalCount").GetInt32());
        Assert.Equal(100, json.GetProperty("PageSize").GetInt32());
        Assert.Equal(100, json.GetProperty("Items").GetArrayLength());

        var optRes = Assert.IsType<OkObjectResult>(await ctrl.GetOptions());
        var optJson = JsonSerializer.SerializeToElement(optRes.Value);
        Assert.Equal(115, optJson.GetArrayLength());
    }

    [Fact]
    public async Task AuditLogs_StableSortWithIdenticalTimestamps_NoDuplicatesAcrossPages()
    {
        var sameTime = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        for (int i = 1; i <= 30; i++)
        {
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = 1,
                Action = i % 3 == 0 ? "SPECIAL_ACTION" : "NORMAL_ACTION",
                EntityType = "Product",
                EntityId = i.ToString(),
                Details = $"Log entry {i}",
                CreatedAt = sameTime
            });
        }
        await _db.SaveChangesAsync();

        var ctrl = new UsersController(_db);
        AttachAdmin(ctrl);

        var p1 = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await ctrl.GetAuditLogs(null, page: 1, pageSize: 10)).Value);
        var p2 = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await ctrl.GetAuditLogs(null, page: 2, pageSize: 10)).Value);
        var p3 = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await ctrl.GetAuditLogs(null, page: 3, pageSize: 10)).Value);

        var allIds = p1.GetProperty("Items").EnumerateArray()
            .Concat(p2.GetProperty("Items").EnumerateArray())
            .Concat(p3.GetProperty("Items").EnumerateArray())
            .Select(x => x.GetProperty("Id").GetInt32())
            .ToList();

        Assert.Equal(30, allIds.Count);
        Assert.Equal(30, allIds.Distinct().Count());
        Assert.Equal(allIds.OrderByDescending(x => x).ToList(), allIds);

        var filtered = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await ctrl.GetAuditLogs("SPECIAL_ACTION", page: 1, pageSize: 5)).Value);
        Assert.Equal(10, filtered.GetProperty("TotalCount").GetInt32());
        Assert.Equal(5, filtered.GetProperty("Items").GetArrayLength());
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
