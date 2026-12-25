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

public class VoucherDraftWorkflowTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public VoucherDraftWorkflowTests()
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
            new User { Username = "thukho1", PasswordHash = "hash", FullName = "Thủ kho 1", Role = UserRoles.Warehouse },
            new User { Username = "thukho2", PasswordHash = "hash", FullName = "Thủ kho 2", Role = UserRoles.Warehouse }
        );
        _db.Warehouses.Add(new Warehouse { Code = "KHO-1", Name = "Kho 1" });
        _db.Categories.Add(new Category { Name = "Thực phẩm" });
        _db.Units.Add(new Unit { Name = "Thùng", Symbol = "thùng" });
        _db.Suppliers.Add(new Supplier { Code = "NCC1", Name = "NCC Test" });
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

    [Fact]
    public async Task AdminRejectsWithReason_AndCreatorSeesStatusAndReason()
    {
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        var draftCtrl = new VoucherDraftsController(_db);

        AttachUser(inCtrl, 2, UserRoles.Warehouse); // thukho1 creates draft
        var draftId = GetId(await inCtrl.Create(new CreateStockInRequest(
            1, 1, null, 0, null, "Nhập thử", new List<StockInItemRequest> { new(1, "BC-D1", 5, 100_000, 120_000, null) })));

        // Admin must provide reason to reject
        AttachUser(draftCtrl, 1, UserRoles.Admin);
        Assert.IsType<BadRequestObjectResult>(await draftCtrl.Reject(draftId, new ActionReasonRequest("   ")));
        Assert.IsType<OkObjectResult>(await draftCtrl.Reject(draftId, new ActionReasonRequest("Sai đơn giá nhập so với báo giá")));

        // Rejected draft cannot be approved or rejected again
        AttachUser(inCtrl, 1, UserRoles.Admin);
        Assert.IsType<BadRequestObjectResult>(await inCtrl.Approve(draftId));
        Assert.IsType<BadRequestObjectResult>(await draftCtrl.Reject(draftId, new ActionReasonRequest("Từ chối lần 2")));

        // Creator (thukho1) sees Rejected status and reason via includeHistory=true
        AttachUser(draftCtrl, 2, UserRoles.Warehouse);
        var creatorRes = Assert.IsType<OkObjectResult>(await draftCtrl.GetPending("PN", includeHistory: true));
        var creatorDoc = JsonDocument.Parse(JsonSerializer.Serialize(creatorRes.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var item = Assert.Single(creatorDoc.RootElement.EnumerateArray());
        Assert.Equal(VoucherDraftStatus.Rejected, item.GetProperty("status").GetString());
        Assert.Equal("Sai đơn giá nhập so với báo giá", item.GetProperty("reason").GetString());

        // Another warehouse user (thukho2) does NOT see thukho1's rejected history
        AttachUser(draftCtrl, 3, UserRoles.Warehouse);
        var otherRes = Assert.IsType<OkObjectResult>(await draftCtrl.GetPending("PN", includeHistory: true));
        var otherDoc = JsonDocument.Parse(JsonSerializer.Serialize(otherRes.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Empty(otherDoc.RootElement.EnumerateArray());

        Assert.Contains(await _db.AuditLogs.ToListAsync(), a => a.Action == "REJECT_VOUCHER_DRAFT" && a.Details!.Contains("Sai đơn giá"));
    }

    [Fact]
    public async Task CreatorCanWithdrawOwnDraft_ButOtherUsersCannot()
    {
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        var draftCtrl = new VoucherDraftsController(_db);

        AttachUser(inCtrl, 2, UserRoles.Warehouse); // thukho1 creates
        var draftId = GetId(await inCtrl.Create(new CreateStockInRequest(
            1, 1, null, 0, null, null, new List<StockInItemRequest> { new(1, "BC-D2", 5, 100_000, 120_000, null) })));

        // thukho2 cannot withdraw thukho1's draft -> 403
        AttachUser(draftCtrl, 3, UserRoles.Warehouse);
        var forbidden = Assert.IsType<ObjectResult>(await draftCtrl.Withdraw(draftId, new OptionalReasonRequest("Rút hộ")));
        Assert.Equal(403, forbidden.StatusCode);

        // Even Admin cannot withdraw another user's draft via Withdraw -> 403
        AttachUser(draftCtrl, 1, UserRoles.Admin);
        var adminForbidden = Assert.IsType<ObjectResult>(await draftCtrl.Withdraw(draftId, new OptionalReasonRequest("Admin rút")));
        Assert.Equal(403, adminForbidden.StatusCode);

        // Creator (thukho1) withdraws own draft -> Withdrawn
        AttachUser(draftCtrl, 2, UserRoles.Warehouse);
        Assert.IsType<OkObjectResult>(await draftCtrl.Withdraw(draftId, new OptionalReasonRequest("Nhập nhầm số lượng")));

        var draft = await _db.VoucherDrafts.FindAsync(draftId);
        Assert.Equal(VoucherDraftStatus.Withdrawn, draft!.Status);
        Assert.Equal("Nhập nhầm số lượng", draft.Reason);
        Assert.Contains(await _db.AuditLogs.ToListAsync(), a => a.Action == "WITHDRAW_VOUCHER_DRAFT");

        // Cannot approve after withdraw
        AttachUser(inCtrl, 1, UserRoles.Admin);
        Assert.IsType<BadRequestObjectResult>(await inCtrl.Approve(draftId));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
