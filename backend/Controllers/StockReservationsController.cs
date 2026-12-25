using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class StockReservationsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<StockReservationsController> _logger;
    public StockReservationsController(AppDbContext db, ILogger<StockReservationsController> logger)
    {
        _db = db;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.StockReservations
            .Include(r => r.Warehouse)
            .Include(r => r.Customer)
            .Include(r => r.User)
            .Include(r => r.Details).ThenInclude(d => d.Product)
            .Include(r => r.Details).ThenInclude(d => d.InventoryBatch)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(r => r.Status == status);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(r =>
                r.Code.ToLower().Contains(term) ||
                r.Customer.Name.ToLower().Contains(term) ||
                (r.Note != null && r.Note.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var list = await query
            .OrderByDescending(r => r.ReservationDate)
            .ThenByDescending(r => r.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .Select(r => new
            {
                r.Id,
                r.Code,
                r.WarehouseId,
                WarehouseName = r.Warehouse.Name,
                r.CustomerId,
                CustomerName = r.Customer.Name,
                r.ReservationDate,
                r.ExpiresAt,
                r.Status,
                r.FulfilledStockOutId,
                r.Note,
                CreatedBy = r.User.FullName,
                TotalAmount = r.Details.Sum(d => d.Quantity * d.UnitPrice),
                Details = r.Details.Select(d => new
                {
                    d.Id,
                    ProductSku = d.Product.Sku,
                    ProductName = d.Product.Name,
                    BatchCode = d.InventoryBatch.BatchCode,
                    Barcode = d.InventoryBatch.Barcode,
                    d.Quantity,
                    d.UnitPrice,
                    TotalPrice = d.Quantity * d.UnitPrice
                })
            })
            .ToListAsync();

        return Ok(new PagedResult<object>(list.Cast<object>().ToList(), totalCount, pNum, pSize));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create([FromBody] CreateReservationRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var warehouse = await _db.Warehouses.FindAsync(request.WarehouseId);
            if (warehouse == null) return BadRequest(new { message = "Kho không tồn tại." });

            var customer = await _db.Customers.FindAsync(request.CustomerId);
            if (customer == null) return BadRequest(new { message = "Khách hàng không tồn tại." });

            if (request.ExpiresAt <= DateTime.UtcNow)
                return BadRequest(new { message = "Hạn giữ chỗ phải ở tương lai." });
            if (request.Details.Select(d => d.InventoryBatchId).Distinct().Count() != request.Details.Count)
                return BadRequest(new { message = "Mỗi lô chỉ được chọn một lần." });
            var batchIds = request.Details.Select(d => d.InventoryBatchId).Distinct().ToList();
            var batches = await _db.InventoryBatches
                .Include(b => b.Product)
                .Where(b => batchIds.Contains(b.Id) && b.WarehouseId == request.WarehouseId)
                .ToDictionaryAsync(b => b.Id);

            if (batches.Count != batchIds.Count)
                return BadRequest(new { message = "Có lô hàng không thuộc kho đã chọn." });

            var code = $"DH-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}";
            var reservation = new StockReservation
            {
                Code = code,
                WarehouseId = request.WarehouseId,
                CustomerId = request.CustomerId,
                UserId = userId,
                ExpiresAt = request.ExpiresAt ?? DateTime.UtcNow.AddDays(3),
                Status = ReservationStatus.Pending,
                Note = request.Note?.Trim()
            };

            var now = DateTime.UtcNow;
            foreach (var item in request.Details)
            {
                var batch = batches[item.InventoryBatchId];
                if (batch.ExpiryDate.HasValue && batch.ExpiryDate.Value < now)
                {
                    return BadRequest(new
                    {
                        message = $"Lô '{batch.BatchCode}' đã hết hạn sử dụng, không thể giữ chỗ."
                    });
                }
                if (batch.AvailableQuantity < item.Quantity)
                {
                    return BadRequest(new
                    {
                        message = $"Lô '{batch.BatchCode}' không đủ tồn khả dụng để giữ chỗ (Khả dụng: {batch.AvailableQuantity}, Đặt: {item.Quantity})."
                    });
                }

                batch.ReservedQuantity += item.Quantity;
                var price = item.UnitPrice.HasValue && item.UnitPrice.Value > 0 ? item.UnitPrice.Value : batch.SalePrice;

                reservation.Details.Add(new StockReservationDetail
                {
                    ProductId = batch.ProductId,
                    InventoryBatchId = batch.Id,
                    Quantity = item.Quantity,
                    UnitPrice = price
                });
            }

            _db.StockReservations.Add(reservation);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { reservation.Id, reservation.Code });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi tạo đơn đặt hàng giữ chỗ (WarehouseId={WarehouseId}, CustomerId={CustomerId})",
                request.WarehouseId, request.CustomerId);
            return StatusCode(500, new { message = "Lỗi khi tạo đơn đặt hàng giữ chỗ. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("{id:int}/fulfill")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Fulfill(int id)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var reservation = await _db.StockReservations
                .Include(r => r.Customer)
                .Include(r => r.Details).ThenInclude(d => d.InventoryBatch)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null) return NotFound();
            if (reservation.Status != ReservationStatus.Pending)
                return BadRequest(new { message = "Đơn đặt hàng không ở trạng thái Chờ xuất." });

            if (reservation.ExpiresAt <= DateTime.UtcNow)
                return BadRequest(new { message = "Đơn giữ chỗ đã hết hạn." });

            var request = new CreateStockOutRequest(reservation.WarehouseId, reservation.CustomerId,
                null, 0, DateTime.UtcNow.AddDays(15), $"Xuất từ đơn giữ chỗ {reservation.Code}", "MANUAL",
                reservation.Details.Select(d => new StockOutItemRequest(d.InventoryBatchId, null, d.Quantity, d.UnitPrice)).ToList(), reservation.Id);
            var draft = await VoucherDraftService.CreateAsync(_db, "PX", userId, request);
            reservation.Status = ReservationStatus.AwaitingApproval;
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { message = $"Đã lập phiếu {draft.Code} chờ duyệt.", draftId = draft.Id });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi xuất kho từ đơn đặt hàng (ReservationId={ReservationId})", id);
            return StatusCode(500, new { message = "Lỗi khi xuất kho từ đơn đặt hàng. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Cancel(int id)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var reservation = await _db.StockReservations
                .Include(r => r.Details).ThenInclude(d => d.InventoryBatch)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null) return NotFound();
            if (reservation.Status is not (ReservationStatus.Pending or ReservationStatus.AwaitingApproval))
                return BadRequest(new { message = "Chỉ có thể hủy đơn đang giữ chỗ." });

            foreach (var d in reservation.Details)
            {
                d.InventoryBatch.ReservedQuantity = Math.Max(0, d.InventoryBatch.ReservedQuantity - d.Quantity);
            }

            reservation.Status = ReservationStatus.Cancelled;
            await VoucherDraftService.CancelReservationDraftsAsync(_db, reservation.Id);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { message = $"Đã hủy đơn giữ chỗ {reservation.Code} và giải phóng tồn kho." });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi hủy đơn giữ chỗ (ReservationId={ReservationId})", id);
            return StatusCode(500, new { message = "Lỗi khi hủy đơn giữ chỗ. Vui lòng thử lại sau." });
        }
    }
}
