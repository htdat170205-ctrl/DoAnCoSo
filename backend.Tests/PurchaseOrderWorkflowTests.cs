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

public class PurchaseOrderWorkflowTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;

    public PurchaseOrderWorkflowTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        _db.Users.Add(new User { Username = "admin", PasswordHash = "hash", FullName = "Admin", Role = UserRoles.Admin });
        _db.Warehouses.Add(new Warehouse { Code = "KHO-1", Name = "Kho 1" });
        _db.Categories.Add(new Category { Name = "Thực phẩm" });
        _db.Units.Add(new Unit { Name = "Thùng", Symbol = "thùng" });
        _db.Suppliers.Add(new Supplier { Code = "NCC1", Name = "NCC Test" });
        _db.SaveChanges();

        _db.Products.Add(new Product { Sku = "SP01", Name = "Mì gói", CategoryId = 1, UnitId = 1 });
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
    public async Task CancelOrder_RequiresReason_BlocksWhenPendingDraftExists_AndBlocksFurtherStockIn()
    {
        var poCtrl = new PurchaseOrdersController(_db);
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        var draftCtrl = new VoucherDraftsController(_db);
        AttachAdmin(poCtrl); AttachAdmin(inCtrl); AttachAdmin(draftCtrl);

        var poId = GetId(await poCtrl.Create(new OrderRequest(1, 1, "Đơn 1", new List<OrderLineRequest> { new(1, 1, 10, 100_000) })));

        // Cannot close an Open (unreceived) order
        Assert.IsType<BadRequestObjectResult>(await poCtrl.Close(poId, new ActionReasonRequest("Thử đóng khi chưa nhận")));

        // Create a pending StockIn draft for this PO -> Cancel MUST be blocked while draft is Pending
        var draftId = GetId(await inCtrl.Create(new CreateStockInRequest(
            1, 1, null, 0, null, null, new List<StockInItemRequest> { new(1, "BC-PO-1", 4, 100_000, 120_000, null) }, poId)));
        var blockedCancel = Assert.IsType<BadRequestObjectResult>(await poCtrl.Cancel(poId, new ActionReasonRequest("Hủy thử")));
        Assert.Contains("chờ duyệt", blockedCancel.Value!.ToString()!);

        // Cancel the pending draft, then empty reason -> 400; valid reason -> Cancelled
        Assert.IsType<OkObjectResult>(await draftCtrl.Cancel(draftId));
        Assert.IsType<BadRequestObjectResult>(await poCtrl.Cancel(poId, new ActionReasonRequest("   ")));
        Assert.IsType<OkObjectResult>(await poCtrl.Cancel(poId, new ActionReasonRequest("NCC báo hết hàng")));

        var po = await _db.PurchaseOrders.FindAsync(poId);
        Assert.Equal(PurchaseOrderStatus.Cancelled, po!.Status);
        Assert.Equal("NCC báo hết hàng", po.StatusReason);
        Assert.Contains(await _db.AuditLogs.ToListAsync(), a => a.Action == "CANCEL_PURCHASE_ORDER");

        // Cancelled order must not appear in options and cannot receive StockIn
        var options = Assert.IsType<OkObjectResult>(await poCtrl.GetOptions());
        var optJson = JsonDocument.Parse(JsonSerializer.Serialize(options.Value));
        Assert.Equal(0, optJson.RootElement.GetArrayLength());

        Assert.IsType<BadRequestObjectResult>(await inCtrl.Create(new CreateStockInRequest(
            1, 1, null, 0, null, null, new List<StockInItemRequest> { new(1, "BC-PO-2", 4, 100_000, 120_000, null) }, poId)));
    }

    [Fact]
    public async Task ClosePartialOrder_BlocksFurtherStockIn_AndCancellingStockInDoesNotReopenClosedOrder()
    {
        var poCtrl = new PurchaseOrdersController(_db);
        var inCtrl = new StockInsController(_db, NullLogger<StockInsController>.Instance);
        AttachAdmin(poCtrl); AttachAdmin(inCtrl);

        var poId = GetId(await poCtrl.Create(new OrderRequest(1, 1, "Đơn 2", new List<OrderLineRequest> { new(1, 1, 10, 100_000) })));

        // Receive 4 out of 10 -> PO becomes Partial
        var draft1 = GetId(await inCtrl.Create(new CreateStockInRequest(
            1, 1, null, 0, null, null, new List<StockInItemRequest> { new(1, "BC-PO-P1", 4, 100_000, 120_000, null) }, poId)));
        var stockInId = GetId(await inCtrl.Approve(draft1));

        // Partial order cannot be cancelled
        Assert.IsType<BadRequestObjectResult>(await poCtrl.Cancel(poId, new ActionReasonRequest("Thử hủy đơn đã nhận 1 phần")));

        // Close requires reason
        Assert.IsType<BadRequestObjectResult>(await poCtrl.Close(poId, new ActionReasonRequest("")));
        Assert.IsType<OkObjectResult>(await poCtrl.Close(poId, new ActionReasonRequest("NCC ngừng giao phần còn lại")));

        var po = await _db.PurchaseOrders.Include(o => o.Lines).SingleAsync(o => o.Id == poId);
        Assert.Equal(PurchaseOrderStatus.Closed, po.Status);
        Assert.Equal("NCC ngừng giao phần còn lại", po.StatusReason);
        Assert.Contains(await _db.AuditLogs.ToListAsync(), a => a.Action == "CLOSE_PURCHASE_ORDER");

        // Closed order cannot receive more StockIns
        Assert.IsType<BadRequestObjectResult>(await inCtrl.Create(new CreateStockInRequest(
            1, 1, null, 0, null, null, new List<StockInItemRequest> { new(1, "BC-PO-P2", 2, 100_000, 120_000, null) }, poId)));

        // Cancelling the earlier StockIn must NOT reopen the Closed order!
        Assert.IsType<OkObjectResult>(await inCtrl.Cancel(stockInId));
        var poAfterCancel = await _db.PurchaseOrders.Include(o => o.Lines).SingleAsync(o => o.Id == poId);
        Assert.Equal(PurchaseOrderStatus.Closed, poAfterCancel.Status);
        Assert.Equal(0, poAfterCancel.Lines.Single().ReceivedBaseQuantity);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
