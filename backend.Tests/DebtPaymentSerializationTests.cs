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

public class DebtPaymentSerializationTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public DebtPaymentSerializationTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        _db.Users.Add(new User { Username = "admin", PasswordHash = "hash", FullName = "Admin", Role = UserRoles.Admin });
        _db.Users.Add(new User { Username = "ketoan", PasswordHash = "hash", FullName = "Trần Thị Kế Toán", Role = UserRoles.Accountant });
        _db.Warehouses.Add(new Warehouse { Code = "KHO-1", Name = "Kho chính" });
        _db.Categories.Add(new Category { Name = "Thực phẩm" });
        _db.Units.Add(new Unit { Name = "Thùng", Symbol = "thùng" });
        _db.Suppliers.Add(new Supplier { Code = "NCC01", Name = "NCC Test" });
        _db.Customers.Add(new Customer { Code = "KH02", Name = "Cửa hàng Tạp hóa Minh Anh", DebtLimit = 80_000_000 });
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

    private static JsonSerializerOptions CreateApiJsonOptions()
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opts.Converters.Add(new UtcDateTimeJsonConverter());
        opts.Converters.Add(new UtcNullableDateTimeJsonConverter());
        return opts;
    }

    [Fact]
    public async Task CreatePayment_CustomerAndSupplier_SerializeCleanlyWithoutObjectCycle()
    {
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        AttachUser(inCtrl, 1, UserRoles.Admin);
        var inDraftRes = Assert.IsType<OkObjectResult>(await inCtrl.Create(new CreateStockInRequest(
            WarehouseId: 1,
            SupplierId: 1,
            ImportDate: DateTime.UtcNow.AddDays(-2),
            PaidAmount: 0,
            DueDate: DateTime.UtcNow.AddDays(15),
            Note: null,
            Details: new List<StockInItemRequest> { new(1, "BC-01", 20, 100_000, 150_000, null) }
        )));
        var inDraftId = JsonDocument.Parse(JsonSerializer.Serialize(inDraftRes.Value, CreateApiJsonOptions()))
            .RootElement.GetProperty("id").GetInt32();
        Assert.IsType<OkObjectResult>(await inCtrl.Approve(inDraftId));

        var outCtrl = new StockOutsController(_db, NullLogger<StockOutsController>.Instance);
        AttachUser(outCtrl, 1, UserRoles.Admin);
        var outDraftRes = Assert.IsType<OkObjectResult>(await outCtrl.Create(new CreateStockOutRequest(
            WarehouseId: 1,
            CustomerId: 1,
            ExportDate: DateTime.UtcNow.AddDays(-1),
            PaidAmount: 0,
            DueDate: DateTime.UtcNow.AddDays(10),
            Note: null,
            ExportMode: "FEFO",
            Details: new List<StockOutItemRequest> { new(InventoryBatchId: null, ProductId: 1, Quantity: 10, UnitPrice: 150_000) }
        )));
        var outDraftId = JsonDocument.Parse(JsonSerializer.Serialize(outDraftRes.Value, CreateApiJsonOptions()))
            .RootElement.GetProperty("id").GetInt32();
        Assert.IsType<OkObjectResult>(await outCtrl.Approve(outDraftId));

        var debtCtrl = new DebtsController(_db, NullLogger<DebtsController>.Instance);
        AttachUser(debtCtrl, 2, UserRoles.Accountant);

        var custPayRes = Assert.IsType<OkObjectResult>(await debtCtrl.CreatePayment(new CreatePaymentRequest(
            TargetType: PaymentTargetTypes.Customer,
            CustomerId: 1,
            SupplierId: null,
            StockOutId: null,
            StockInId: null,
            Amount: 100_000,
            PaymentDate: null,
            PaymentMethod: "Cash",
            Note: "Test 3"
        )));

        // Must serialize with System.Text.Json without throwing object cycle JsonException
        int custPayId;
        var custJson = JsonSerializer.Serialize(custPayRes.Value, CreateApiJsonOptions());
        using (var doc = JsonDocument.Parse(custJson))
        {
            custPayId = doc.RootElement.GetProperty("id").GetInt32();
            Assert.Equal(PaymentStatus.Pending, doc.RootElement.GetProperty("status").GetString());
            Assert.Equal(100_000m, doc.RootElement.GetProperty("amount").GetDecimal());
            Assert.EndsWith("Z", doc.RootElement.GetProperty("paymentDate").GetString());
        }

        AttachUser(debtCtrl, 1, UserRoles.Admin);
        var custApproveRes = Assert.IsType<OkObjectResult>(await debtCtrl.ApprovePayment(custPayId));
        var custApproveJson = JsonSerializer.Serialize(custApproveRes.Value, CreateApiJsonOptions());
        using (var doc = JsonDocument.Parse(custApproveJson))
        {
            Assert.Equal(PaymentStatus.Approved, doc.RootElement.GetProperty("status").GetString());
            var allocations = doc.RootElement.GetProperty("allocations");
            Assert.Equal(1, allocations.GetArrayLength());
            Assert.Equal(100_000m, allocations[0].GetProperty("amount").GetDecimal());
        }

        AttachUser(debtCtrl, 2, UserRoles.Accountant);
        var supPayRes = Assert.IsType<OkObjectResult>(await debtCtrl.CreatePayment(new CreatePaymentRequest(
            TargetType: PaymentTargetTypes.Supplier,
            CustomerId: null,
            SupplierId: 1,
            StockOutId: null,
            StockInId: null,
            Amount: 250_000,
            PaymentDate: null,
            PaymentMethod: "BankTransfer",
            Note: "Chi NCC"
        )));

        int supPayId;
        var supJson = JsonSerializer.Serialize(supPayRes.Value, CreateApiJsonOptions());
        using (var doc = JsonDocument.Parse(supJson))
        {
            supPayId = doc.RootElement.GetProperty("id").GetInt32();
            Assert.Equal(PaymentStatus.Pending, doc.RootElement.GetProperty("status").GetString());
            Assert.Equal(250_000m, doc.RootElement.GetProperty("amount").GetDecimal());
            Assert.EndsWith("Z", doc.RootElement.GetProperty("paymentDate").GetString());
        }

        AttachUser(debtCtrl, 1, UserRoles.Admin);
        var supApproveRes = Assert.IsType<OkObjectResult>(await debtCtrl.ApprovePayment(supPayId));
        var supApproveJson = JsonSerializer.Serialize(supApproveRes.Value, CreateApiJsonOptions());
        using (var doc = JsonDocument.Parse(supApproveJson))
        {
            Assert.Equal(PaymentStatus.Approved, doc.RootElement.GetProperty("status").GetString());
            var allocations = doc.RootElement.GetProperty("allocations");
            Assert.Equal(1, allocations.GetArrayLength());
            Assert.Equal(250_000m, allocations[0].GetProperty("amount").GetDecimal());
        }
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
