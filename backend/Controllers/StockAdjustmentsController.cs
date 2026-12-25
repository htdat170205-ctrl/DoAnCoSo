using WarehouseDebt.Api.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class StockAdjustmentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<StockAdjustmentsController> _logger;
    private readonly TimeProvider _timeProvider;
    public StockAdjustmentsController(AppDbContext db, ILogger<StockAdjustmentsController> logger, TimeProvider? timeProvider = null)
    {
        _db = db;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? warehouseId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.StockAdjustments
            .Include(a => a.Warehouse)
            .Include(a => a.User)
            .Include(a => a.ApprovedByUser)
            .Include(a => a.RejectedByUser)
            .Include(a => a.Details).ThenInclude(d => d.InventoryBatch).ThenInclude(b => b.Product)
            .AsQueryable();

        if (warehouseId.HasValue) query = query.Where(a => a.WarehouseId == warehouseId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(a => a.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(a =>
                a.Code.ToLower().Contains(term) ||
                a.Warehouse.Name.ToLower().Contains(term) ||
                (a.Reason != null && a.Reason.ToLower().Contains(term)) ||
                (a.RejectionReason != null && a.RejectionReason.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var list = await query
            .OrderByDescending(a => a.AdjustmentDate)
            .ThenByDescending(a => a.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .Select(a => new
            {
                a.Id,
                a.Code,
                a.Status,
                a.WarehouseId,
                WarehouseName = a.Warehouse.Name,
                CreatedBy = a.User.FullName,
                ApprovedBy = a.ApprovedByUser != null ? a.ApprovedByUser.FullName : null,
                a.ApprovedAt,
                RejectedBy = a.RejectedByUser != null ? a.RejectedByUser.FullName : null,
                a.RejectedAt,
                a.RejectionReason,
                a.AdjustmentDate,
                a.Reason,
                Details = a.Details.Select(d => new
                {
                    d.Id,
                    d.InventoryBatchId,
                    BatchCode = d.InventoryBatch.BatchCode,
                    Barcode = d.InventoryBatch.Barcode,
                    ProductSku = d.InventoryBatch.Product.Sku,
                    ProductName = d.InventoryBatch.Product.Name,
                    d.SystemQuantity,
                    d.ActualQuantity,
                    d.Difference
                })
            })
            .ToListAsync();

        return Ok(new PagedResult<object>(list.Cast<object>().ToList(), totalCount, pNum, pSize));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create([FromBody] CreateStockAdjustmentRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var adjustDate = _timeProvider.GetUtcNow().UtcDateTime;

        var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, adjustDate);
        if (periodErr != null) return BadRequest(new { message = periodErr });

        if (string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "Vui lòng nhập lý do kiểm kê." });

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var warehouse = await _db.Warehouses.FindAsync(request.WarehouseId);
            if (warehouse == null) return BadRequest(new { message = "Kho không tồn tại." });

            var batchIds = request.Details.Select(d => d.InventoryBatchId).Distinct().ToList();
            if (batchIds.Count != request.Details.Count)
                return BadRequest(new { message = "Không được chọn trùng lô hàng trong cùng một phiếu kiểm kê." });

            var batches = await _db.InventoryBatches
                .Where(b => batchIds.Contains(b.Id) && b.WarehouseId == request.WarehouseId)
                .ToDictionaryAsync(b => b.Id);

            if (batches.Count != batchIds.Count)
                return BadRequest(new { message = "Có lô hàng không thuộc kho đã chọn." });

            var code = $"KK-{adjustDate:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}";
            var reason = request.Reason.Trim();

            var adjustment = new StockAdjustment
            {
                Code = code,
                Status = StockAdjustmentStatus.Pending,
                WarehouseId = request.WarehouseId,
                UserId = userId,
                AdjustmentDate = adjustDate,
                Reason = reason
            };

            foreach (var item in request.Details)
            {
                var batch = batches[item.InventoryBatchId];
                if (item.ActualQuantity < batch.ReservedQuantity)
                    return BadRequest(new { message = $"Tồn thực tế của lô '{batch.BatchCode}' không thể thấp hơn số lượng đang giữ chỗ ({batch.ReservedQuantity})." });

                var systemQty = batch.RemainingQuantity;
                var diff = item.ActualQuantity - systemQty;

                adjustment.Details.Add(new StockAdjustmentDetail
                {
                    InventoryBatchId = batch.Id,
                    SystemQuantity = systemQty,
                    ActualQuantity = item.ActualQuantity,
                    Difference = diff
                });
            }

            _db.StockAdjustments.Add(adjustment);
            await _db.SaveChangesAsync();

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CREATE_STOCK_ADJUSTMENT",
                EntityType = "StockAdjustment",
                EntityId = adjustment.Code,
                Details = $"Lập phiếu kiểm kê chờ duyệt {adjustment.Code} tại kho {warehouse.Name}. Lý do: {reason}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { adjustment.Id, adjustment.Code, adjustment.Status });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi lập phiếu kiểm kê kho (WarehouseId={WarehouseId})", request.WarehouseId);
            return StatusCode(500, new { message = "Lỗi khi lập phiếu kiểm kê kho. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("{id:int}/approve")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Approve(int id)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var adjustment = await _db.StockAdjustments
                .Include(a => a.Warehouse)
                .Include(a => a.Details).ThenInclude(d => d.InventoryBatch)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (adjustment == null) return NotFound(new { message = "Phiếu kiểm kê không tồn tại." });
            if (adjustment.Status != StockAdjustmentStatus.Pending)
                return BadRequest(new { message = "Phiếu kiểm kê không ở trạng thái chờ duyệt." });

            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var origPeriodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, adjustment.AdjustmentDate);
            if (origPeriodErr != null) return BadRequest(new { message = origPeriodErr });
            var nowPeriodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, now);
            if (nowPeriodErr != null) return BadRequest(new { message = nowPeriodErr });

            foreach (var detail in adjustment.Details)
            {
                var batch = detail.InventoryBatch;
                if (batch.RemainingQuantity != detail.SystemQuantity)
                {
                    return BadRequest(new
                    {
                        message = $"Tồn kho lô '{batch.BatchCode}' đã thay đổi từ lúc lập phiếu (lúc lập: {detail.SystemQuantity}, hiện tại: {batch.RemainingQuantity}). Vui lòng kiểm kê lại."
                    });
                }
                if (detail.ActualQuantity < batch.ReservedQuantity)
                {
                    return BadRequest(new
                    {
                        message = $"Tồn thực tế của lô '{batch.BatchCode}' không thể thấp hơn số lượng đang giữ chỗ ({batch.ReservedQuantity})."
                    });
                }
            }

            foreach (var detail in adjustment.Details)
            {
                var batch = detail.InventoryBatch;
                batch.RemainingQuantity = detail.ActualQuantity;

                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = adjustment.WarehouseId,
                    ProductId = batch.ProductId,
                    InventoryBatchId = batch.Id,
                    BatchCode = batch.BatchCode,
                    TransactionType = StockCardTransactionTypes.Adjust,
                    ReferenceCode = adjustment.Code,
                    QuantityChange = detail.Difference,
                    BalanceAfter = detail.ActualQuantity,
                    Note = string.IsNullOrWhiteSpace(adjustment.Reason) ? $"Kiểm kê lô {batch.BatchCode}" : adjustment.Reason,
                    CreatedByUserId = userId,
                    CreatedAt = now
                });
            }

            adjustment.Status = StockAdjustmentStatus.Approved;
            adjustment.ApprovedByUserId = userId;
            adjustment.ApprovedAt = now;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "APPROVE_STOCK_ADJUSTMENT",
                EntityType = "StockAdjustment",
                EntityId = adjustment.Code,
                Details = $"Duyệt phiếu kiểm kê {adjustment.Code} tại kho {adjustment.Warehouse.Name}. Lý do kiểm kê: {adjustment.Reason ?? "-"}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { message = $"Đã duyệt phiếu kiểm kê {adjustment.Code} và cập nhật tồn kho.", adjustment.Id, adjustment.Code, adjustment.Status });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu kiểm kê hoặc tồn kho đã thay đổi bởi giao dịch khác. Vui lòng tải lại và kiểm kê lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi duyệt phiếu kiểm kê (StockAdjustmentId={AdjustmentId})", id);
            return StatusCode(500, new { message = "Lỗi khi duyệt phiếu kiểm kê. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("{id:int}/reject")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Reject(int id, [FromBody] ActionReasonRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "Vui lòng nhập lý do từ chối phiếu kiểm kê." });

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var reason = request.Reason.Trim();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var adjustment = await _db.StockAdjustments.FirstOrDefaultAsync(a => a.Id == id);
            if (adjustment == null) return NotFound(new { message = "Phiếu kiểm kê không tồn tại." });
            if (adjustment.Status != StockAdjustmentStatus.Pending)
                return BadRequest(new { message = "Phiếu kiểm kê không ở trạng thái chờ duyệt." });

            adjustment.Status = StockAdjustmentStatus.Rejected;
            adjustment.RejectedByUserId = userId;
            adjustment.RejectedAt = DateTime.UtcNow;
            adjustment.RejectionReason = reason;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "REJECT_STOCK_ADJUSTMENT",
                EntityType = "StockAdjustment",
                EntityId = adjustment.Code,
                Details = $"Từ chối phiếu kiểm kê {adjustment.Code}. Lý do: {reason}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { message = $"Đã từ chối phiếu kiểm kê {adjustment.Code}.", adjustment.Id, adjustment.Code, adjustment.Status, adjustment.RejectionReason });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu kiểm kê đã được xử lý bởi giao dịch khác. Vui lòng tải lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi từ chối phiếu kiểm kê (StockAdjustmentId={AdjustmentId})", id);
            return StatusCode(500, new { message = "Lỗi khi từ chối phiếu kiểm kê. Vui lòng thử lại sau." });
        }
    }
}
