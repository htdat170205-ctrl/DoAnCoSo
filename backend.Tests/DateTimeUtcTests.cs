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

public class DateTimeUtcTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly AppDbContext _db;

    public DateTimeUtcTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(_options);
        _db.Database.EnsureCreated();

        _db.Users.Add(new User { Username = "admin", PasswordHash = "hash", FullName = "Admin", Role = UserRoles.Admin });
        _db.Warehouses.Add(new Warehouse { Code = "KHO-HCM", Name = "Kho Chi Nhánh TP.HCM" });
        _db.Categories.Add(new Category { Name = "Thực phẩm" });
        _db.Units.Add(new Unit { Name = "Gói", Symbol = "gói" });
        _db.Suppliers.Add(new Supplier { Code = "NCC1", Name = "NCC Test" });
        _db.Customers.Add(new Customer { Code = "KH1", Name = "TEST Hạn mức", DebtLimit = 10_000_000 });
        _db.SaveChanges();

        _db.Products.Add(new Product { Sku = "SP001", Name = "Mì Hảo Hảo", CategoryId = 1, UnitId = 1 });
        _db.SaveChanges();

        _db.InventoryBatches.Add(new InventoryBatch
        {
            ProductId = 1,
            WarehouseId = 1,
            BatchCode = "LO-SP001-01",
            Barcode = "BC-SP001-01",
            InitialQuantity = 50,
            RemainingQuantity = 50,
            ImportPrice = 3000,
            SalePrice = 5000,
            ImportDate = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc)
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

    private static JsonSerializerOptions CreateApiJsonOptions()
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opts.Converters.Add(new UtcDateTimeJsonConverter());
        opts.Converters.Add(new UtcNullableDateTimeJsonConverter());
        return opts;
    }

    [Fact]
    public void UtcJsonConverters_AlwaysSerializeWithZ_AndDeserializeOffsetsToUtc()
    {
        var opts = CreateApiJsonOptions();

        var unspecified = new DateTime(2026, 12, 25, 12, 5, 0, DateTimeKind.Unspecified);
        var json = JsonSerializer.Serialize(unspecified, opts);
        Assert.Equal("\"2026-12-25T12:05:00Z\"", json);

        var parsedFromVn = JsonSerializer.Deserialize<DateTime>("\"2026-12-25T19:05:00+07:00\"", opts);
        Assert.Equal(DateTimeKind.Utc, parsedFromVn.Kind);
        Assert.Equal(new DateTime(2026, 12, 25, 12, 5, 0, DateTimeKind.Utc), parsedFromVn);

        var parsedFromZ = JsonSerializer.Deserialize<DateTime?>("\"2026-12-25T12:05:00Z\"", opts);
        Assert.NotNull(parsedFromZ);
        Assert.Equal(DateTimeKind.Utc, parsedFromZ!.Value.Kind);
        Assert.Equal(new DateTime(2026, 12, 25, 12, 5, 0, DateTimeKind.Utc), parsedFromZ.Value);

        Assert.Equal("null", JsonSerializer.Serialize<DateTime?>(null, opts));
        Assert.Null(JsonSerializer.Deserialize<DateTime?>("null", opts));
    }

    [Fact]
    public async Task StockOut_CreateDraftAndApprove_PersistsAndSerializesUtcWithZ_MatchingVietnamTime()
    {
        var outCtrl = new StockOutsController(_db, NullLogger<StockOutsController>.Instance);
        AttachAdmin(outCtrl);

        // User creates StockOut at 2026-12-25 19:05 Vietnam time (UTC+7) -> 2026-12-25T12:05:00Z
        var exportDateUtc = new DateTime(2026, 12, 25, 12, 5, 0, DateTimeKind.Utc);
        var createRes = Assert.IsType<OkObjectResult>(await outCtrl.Create(new CreateStockOutRequest(
            WarehouseId: 1,
            CustomerId: 1,
            ExportDate: exportDateUtc,
            PaidAmount: 0,
            DueDate: null,
            Note: "Test múi giờ",
            ExportMode: "FEFO",
            Details: new List<StockOutItemRequest> { new(ProductId: 1, InventoryBatchId: null, Quantity: 2, UnitPrice: 5000) }
        )));

        var draftJson = JsonDocument.Parse(JsonSerializer.Serialize(createRes.Value, CreateApiJsonOptions()));
        var draftId = draftJson.RootElement.GetProperty("id").GetInt32();

        // Read back through a fresh DbContext to ensure EF Core materializes DateTimeKind.Utc from DB
        await using (var readDb = new AppDbContext(_options))
        {
            var draft = await readDb.VoucherDrafts.AsNoTracking().SingleAsync(d => d.Id == draftId);
            Assert.Equal(DateTimeKind.Utc, draft.CreatedAt.Kind);

            var draftsCtrl = new VoucherDraftsController(readDb);
            AttachAdmin(draftsCtrl);
            var pendingRes = Assert.IsType<OkObjectResult>(await draftsCtrl.GetPending("PX"));
            var pendingJson = JsonSerializer.Serialize(pendingRes.Value, CreateApiJsonOptions());
            using var pendingDoc = JsonDocument.Parse(pendingJson);
            var createdAtStr = pendingDoc.RootElement[0].GetProperty("createdAt").GetString();
            Assert.NotNull(createdAtStr);
            Assert.EndsWith("Z", createdAtStr);
        }

        // Approve draft and verify persisted StockOut.ExportDate comes back as UTC with 'Z'
        Assert.IsType<OkObjectResult>(await outCtrl.Approve(draftId));

        await using (var verifyDb = new AppDbContext(_options))
        {
            var saved = await verifyDb.StockOuts.AsNoTracking().SingleAsync();
            Assert.Equal(DateTimeKind.Utc, saved.ExportDate.Kind);
            Assert.Equal(exportDateUtc, saved.ExportDate);

            // Business time (Asia/Ho_Chi_Minh, UTC+7) must be 19:05
            var vnTime = DebtLedgerService.ToBusinessTime(saved.ExportDate);
            Assert.Equal(new DateTime(2026, 12, 25, 19, 5, 0), vnTime);

            var verifyCtrl = new StockOutsController(verifyDb, NullLogger<StockOutsController>.Instance);
            AttachAdmin(verifyCtrl);
            var listRes = Assert.IsType<OkObjectResult>(await verifyCtrl.GetAll());
            var listJson = JsonSerializer.Serialize(listRes.Value, CreateApiJsonOptions());
            using var listDoc = JsonDocument.Parse(listJson);
            var exportDateStr = listDoc.RootElement.GetProperty("items")[0].GetProperty("exportDate").GetString();
            Assert.Equal("2026-12-25T12:05:00Z", exportDateStr);
        }
    }

    [Fact]
    public async Task Replenishment_GetSuggestions_WorksWithUtcDateTimeConverter()
    {
        var outCtrl = new StockOutsController(_db, NullLogger<StockOutsController>.Instance);
        AttachAdmin(outCtrl);

        var createRes = Assert.IsType<OkObjectResult>(await outCtrl.Create(new CreateStockOutRequest(
            WarehouseId: 1,
            CustomerId: 1,
            ExportDate: DateTime.UtcNow.AddDays(-1),
            PaidAmount: 0,
            DueDate: null,
            Note: null,
            ExportMode: "FEFO",
            Details: new List<StockOutItemRequest> { new(ProductId: 1, InventoryBatchId: null, Quantity: 3, UnitPrice: 5000) }
        )));
        var draftId = JsonDocument.Parse(JsonSerializer.Serialize(createRes.Value, CreateApiJsonOptions()))
            .RootElement.GetProperty("id").GetInt32();
        Assert.IsType<OkObjectResult>(await outCtrl.Approve(draftId));

        await using var readDb = new AppDbContext(_options);
        var replenishmentCtrl = new ReplenishmentController(readDb);
        AttachAdmin(replenishmentCtrl);
        var suggestionsRes = Assert.IsType<OkObjectResult>(await replenishmentCtrl.GetSuggestions(warehouseId: 1));
        Assert.NotNull(suggestionsRes.Value);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
