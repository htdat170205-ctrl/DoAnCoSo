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
    public StockAdjustmentsController(AppDbContext db, ILogger<StockAdjustmentsController> logger)
    {
        _db = db;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? warehouseId = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.StockAdjustments
            .Include(a => a.Warehouse)
            .Include(a => a.User)
            .Include(a => a.Details).ThenInclude(d => d.InventoryBatch).ThenInclude(b => b.Product)
            .AsQueryable();

        if (warehouseId.HasValue) query = query.Where(a => a.WarehouseId == warehouseId.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(a =>
                a.Code.ToLower().Contains(term) ||
                a.Warehouse.Name.ToLower().Contains(term) ||
                (a.Reason != null && a.Reason.ToLower().Contains(term)));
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
                a.WarehouseId,
                WarehouseName = a.Warehouse.Name,
                CreatedBy = a.User.FullName,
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

            var code = $"KK-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}";
            var adjustDate = request.AdjustmentDate ?? DateTime.UtcNow;

            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, adjustDate);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            var adjustment = new StockAdjustment
            {
                Code = code,
                WarehouseId = request.WarehouseId,
                UserId = userId,
                AdjustmentDate = adjustDate,
                Reason = request.Reason?.Trim()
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

                batch.RemainingQuantity = item.ActualQuantity;

                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = request.WarehouseId,
                    ProductId = batch.ProductId,
                    InventoryBatchId = batch.Id,
                    BatchCode = batch.BatchCode,
                    TransactionType = StockCardTransactionTypes.Adjust,
                    ReferenceCode = code,
                    QuantityChange = diff,
                    BalanceAfter = item.ActualQuantity,
                    Note = string.IsNullOrWhiteSpace(request.Reason) ? $"Kiểm kê lô {batch.BatchCode}" : request.Reason.Trim(),
                    CreatedByUserId = userId,
                    CreatedAt = adjustDate
                });
            }

            _db.StockAdjustments.Add(adjustment);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { adjustment.Id, adjustment.Code });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi kiểm kê điều chỉnh kho (WarehouseId={WarehouseId})", request.WarehouseId);
            return StatusCode(500, new { message = "Lỗi khi kiểm kê điều chỉnh kho. Vui lòng thử lại sau." });
        }
    }
}
