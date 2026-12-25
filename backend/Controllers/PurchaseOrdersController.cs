using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Controllers;

public record ConversionRequest(int UnitId, [Range(0.0001, 1000000)] decimal Factor);
public record OrderLineRequest(int ProductId, int UnitId, [Range(0.0001, 100000000)] decimal Quantity,
    [Range(0, 1000000000000)] decimal UnitPrice);
public record OrderRequest(int SupplierId, int WarehouseId, string? Note,
    [MinLength(1)] List<OrderLineRequest> Lines);

[ApiController, Authorize, Route("api/purchaseorders")]
public class PurchaseOrdersController : ControllerBase
{
    private readonly AppDbContext _db;
    public PurchaseOrdersController(AppDbContext db) => _db = db;

    [HttpGet("conversions")]
    public async Task<IActionResult> Conversions() => Ok(await _db.ProductUnitConversions
        .Select(c => new { c.ProductId, c.UnitId, UnitName = c.Unit.Name, c.Factor }).ToListAsync());

    [HttpPut("conversions/{productId:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> SetConversion(int productId, ConversionRequest request)
    {
        var product = await _db.Products.FindAsync(productId);
        if (product == null || !await _db.Units.AnyAsync(u => u.Id == request.UnitId)) return NotFound();
        if (product.UnitId == request.UnitId) return BadRequest(new { message = "Đơn vị cơ sở có hệ số 1." });
        var conversion = await _db.ProductUnitConversions.FirstOrDefaultAsync(c => c.ProductId == productId && c.UnitId == request.UnitId);
        if (conversion == null)
        {
            conversion = new ProductUnitConversion { ProductId = productId, UnitId = request.UnitId };
            _db.ProductUnitConversions.Add(conversion);
        }
        conversion.Factor = request.Factor;
        await _db.SaveChangesAsync();
        return Ok(new { conversion.ProductId, conversion.UnitId, conversion.Factor });
    }

    [HttpGet("options")]
    public async Task<IActionResult> GetOptions() => Ok(await _db.PurchaseOrders
        .Where(o => o.Status == PurchaseOrderStatus.Open || o.Status == PurchaseOrderStatus.Partial)
        .OrderByDescending(o => o.OrderDate)
        .ThenByDescending(o => o.Id)
        .Select(o => new
        {
            o.Id,
            o.Code,
            o.SupplierId,
            SupplierName = o.Supplier.Name,
            o.WarehouseId,
            WarehouseName = o.Warehouse.Name,
            o.OrderDate,
            o.Status,
            o.Note,
            Lines = o.Lines.Select(l => new
            {
                l.ProductId,
                ProductName = l.Product.Name,
                l.UnitId,
                UnitName = l.Unit.Name,
                l.Factor,
                l.Quantity,
                l.ReceivedBaseQuantity,
                l.UnitPrice
            })
        }).ToListAsync());

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.PurchaseOrders
            .Include(o => o.StatusChangedByUser)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(o => o.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(o =>
                o.Code.ToLower().Contains(term) ||
                o.Supplier.Name.ToLower().Contains(term) ||
                o.Warehouse.Name.ToLower().Contains(term) ||
                (o.Note != null && o.Note.ToLower().Contains(term)) ||
                (o.StatusReason != null && o.StatusReason.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderByDescending(o => o.OrderDate)
            .ThenByDescending(o => o.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .Select(o => new
            {
                o.Id,
                o.Code,
                o.SupplierId,
                SupplierName = o.Supplier.Name,
                o.WarehouseId,
                WarehouseName = o.Warehouse.Name,
                o.OrderDate,
                o.Status,
                o.Note,
                o.StatusReason,
                StatusChangedBy = o.StatusChangedByUser != null ? o.StatusChangedByUser.FullName : null,
                o.StatusChangedAt,
                Lines = o.Lines.Select(l => new
                {
                    l.ProductId,
                    ProductName = l.Product.Name,
                    l.UnitId,
                    UnitName = l.Unit.Name,
                    l.Factor,
                    l.Quantity,
                    l.ReceivedBaseQuantity,
                    l.UnitPrice
                })
            })
            .ToListAsync();

        return Ok(new PagedResult<object>(items.Cast<object>().ToList(), totalCount, pNum, pSize));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create(OrderRequest request)
    {
        if (!await _db.Suppliers.AnyAsync(s => s.Id == request.SupplierId) ||
            !await _db.Warehouses.AnyAsync(w => w.Id == request.WarehouseId)) return BadRequest(new { message = "Kho hoặc nhà cung cấp không tồn tại." });
        if (request.Lines.Select(l => l.ProductId).Distinct().Count() != request.Lines.Count)
            return BadRequest(new { message = "Mỗi sản phẩm chỉ được xuất hiện một lần trong đơn." });
        var order = new PurchaseOrder { Code = $"DM-{Guid.NewGuid():N}"[..24], SupplierId = request.SupplierId,
            WarehouseId = request.WarehouseId, UserId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), Note = request.Note };
        foreach (var line in request.Lines)
        {
            var product = await _db.Products.FindAsync(line.ProductId);
            if (product == null) return BadRequest(new { message = "Sản phẩm không tồn tại." });
            var factor = product.UnitId == line.UnitId ? 1m : await _db.ProductUnitConversions
                .Where(c => c.ProductId == line.ProductId && c.UnitId == line.UnitId).Select(c => (decimal?)c.Factor).FirstOrDefaultAsync();
            if (factor == null) return BadRequest(new { message = "Chưa có hệ số quy đổi cho đơn vị này." });
            if (decimal.Round(line.Quantity * factor.Value, 2) != line.Quantity * factor.Value)
                return BadRequest(new { message = "Số lượng sau quy đổi phải có tối đa 2 chữ số thập phân." });
            order.Lines.Add(new PurchaseOrderLine { ProductId = line.ProductId, UnitId = line.UnitId,
                Factor = factor.Value, Quantity = line.Quantity, UnitPrice = line.UnitPrice });
        }
        _db.PurchaseOrders.Add(order);
        await _db.SaveChangesAsync();
        return Ok(new { order.Id, order.Code });
    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Cancel(int id, [FromBody] ActionReasonRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "Vui lòng nhập lý do hủy đơn mua hàng." });

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var reason = request.Reason.Trim();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var order = await _db.PurchaseOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id);
            if (order == null) return NotFound(new { message = "Đơn mua hàng không tồn tại." });

            if (order.Status != PurchaseOrderStatus.Open || order.Lines.Any(l => l.ReceivedBaseQuantity > 0))
                return BadRequest(new { message = "Chỉ được hủy đơn mua hàng chưa nhận hàng." });

            var pendingDrafts = await _db.VoucherDrafts
                .Where(d => d.Kind == "PN" && d.Status == "Pending")
                .ToListAsync();
            if (pendingDrafts.Any(d => Services.VoucherDraftService.Read<CreateStockInRequest>(d).PurchaseOrderId == id))
                return BadRequest(new { message = "Không thể hủy đơn mua hàng đang có phiếu nhập chờ duyệt." });

            order.Status = PurchaseOrderStatus.Cancelled;
            order.StatusReason = reason;
            order.StatusChangedByUserId = userId;
            order.StatusChangedAt = DateTime.UtcNow;
            order.Revision++;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CANCEL_PURCHASE_ORDER",
                EntityType = "PurchaseOrder",
                EntityId = order.Code,
                Details = $"Hủy đơn mua hàng {order.Code}. Lý do: {reason}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { message = $"Đã hủy đơn mua hàng {order.Code}.", order.Id, order.Code, order.Status, order.StatusReason });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Đơn mua hàng đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
    }

    [HttpPost("{id:int}/close")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Close(int id, [FromBody] ActionReasonRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "Vui lòng nhập lý do đóng đơn mua hàng." });

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var reason = request.Reason.Trim();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var order = await _db.PurchaseOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id);
            if (order == null) return NotFound(new { message = "Đơn mua hàng không tồn tại." });

            if (order.Status != PurchaseOrderStatus.Partial || !order.Lines.Any(l => l.ReceivedBaseQuantity > 0))
                return BadRequest(new { message = "Chỉ được đóng đơn mua hàng đã nhận một phần." });

            var pendingDrafts = await _db.VoucherDrafts
                .Where(d => d.Kind == "PN" && d.Status == "Pending")
                .ToListAsync();
            if (pendingDrafts.Any(d => Services.VoucherDraftService.Read<CreateStockInRequest>(d).PurchaseOrderId == id))
                return BadRequest(new { message = "Không thể đóng đơn mua hàng đang có phiếu nhập chờ duyệt." });

            order.Status = PurchaseOrderStatus.Closed;
            order.StatusReason = reason;
            order.StatusChangedByUserId = userId;
            order.StatusChangedAt = DateTime.UtcNow;
            order.Revision++;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CLOSE_PURCHASE_ORDER",
                EntityType = "PurchaseOrder",
                EntityId = order.Code,
                Details = $"Đóng đơn mua hàng {order.Code}. Lý do: {reason}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { message = $"Đã đóng đơn mua hàng {order.Code}.", order.Id, order.Code, order.Status, order.StatusReason });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Đơn mua hàng đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
    }
}
