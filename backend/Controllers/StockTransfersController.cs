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
public class StockTransfersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<StockTransfersController> _logger;
    private readonly TimeProvider _timeProvider;
    public StockTransfersController(AppDbContext db, ILogger<StockTransfersController> logger, TimeProvider? timeProvider = null)
    {
        _db = db;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? warehouseId = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.StockTransfers
            .Include(t => t.SourceWarehouse)
            .Include(t => t.DestinationWarehouse)
            .Include(t => t.User)
            .Include(t => t.Details).ThenInclude(d => d.Product)
            .Include(t => t.Details).ThenInclude(d => d.SourceBatch)
            .Include(t => t.Details).ThenInclude(d => d.DestinationBatch)
            .AsQueryable();

        if (warehouseId.HasValue)
            query = query.Where(t => t.SourceWarehouseId == warehouseId.Value || t.DestinationWarehouseId == warehouseId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(t =>
                t.Code.ToLower().Contains(term) ||
                t.SourceWarehouse.Name.ToLower().Contains(term) ||
                t.DestinationWarehouse.Name.ToLower().Contains(term) ||
                (t.Note != null && t.Note.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var list = await query
            .OrderByDescending(t => t.TransferDate)
            .ThenByDescending(t => t.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .Select(t => new
            {
                t.Id,
                t.Code,
                t.SourceWarehouseId,
                SourceWarehouseName = t.SourceWarehouse.Name,
                t.DestinationWarehouseId,
                DestinationWarehouseName = t.DestinationWarehouse.Name,
                CreatedBy = t.User.FullName,
                t.TransferDate,
                t.Note,
                Details = t.Details.Select(d => new
                {
                    d.Id,
                    ProductSku = d.Product.Sku,
                    ProductName = d.Product.Name,
                    SourceBatchCode = d.SourceBatch.BatchCode,
                    DestinationBatchCode = d.DestinationBatch.BatchCode,
                    Barcode = d.SourceBatch.Barcode,
                    d.Quantity
                })
            })
            .ToListAsync();

        return Ok(new PagedResult<object>(list.Cast<object>().ToList(), totalCount, pNum, pSize));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create([FromBody] CreateStockTransferRequest request)
    {
        if (request.SourceWarehouseId == request.DestinationWarehouseId)
            return BadRequest(new { message = "Kho xuất và kho nhận phải khác nhau." });

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var srcWh = await _db.Warehouses.FindAsync(request.SourceWarehouseId);
            var dstWh = await _db.Warehouses.FindAsync(request.DestinationWarehouseId);
            if (srcWh == null || dstWh == null)
                return BadRequest(new { message = "Kho xuất hoặc kho nhận không tồn tại." });

            var batchIds = request.Details.Select(d => d.InventoryBatchId).Distinct().ToList();
            var batches = await _db.InventoryBatches
                .Include(b => b.Product)
                .Where(b => batchIds.Contains(b.Id) && b.WarehouseId == request.SourceWarehouseId)
                .ToDictionaryAsync(b => b.Id);

            if (batches.Count != batchIds.Count)
                return BadRequest(new { message = "Có lô hàng không thuộc kho xuất." });

            var reqByBatch = request.Details.GroupBy(d => d.InventoryBatchId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
            foreach (var (bid, qty) in reqByBatch)
            {
                var b = batches[bid];
                if (b.AvailableQuantity < qty)
                    return BadRequest(new { message = $"Lô '{b.BatchCode}' không đủ tồn khả dụng để chuyển (Khả dụng: {b.AvailableQuantity}, Chuyển: {qty})." });
            }

            var transferDate = _timeProvider.GetUtcNow().UtcDateTime;
            var code = $"CK-{transferDate:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}";

            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, transferDate);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            var transfer = new StockTransfer
            {
                Code = code,
                SourceWarehouseId = request.SourceWarehouseId,
                DestinationWarehouseId = request.DestinationWarehouseId,
                UserId = userId,
                TransferDate = transferDate,
                Note = request.Note?.Trim()
            };
            _db.StockTransfers.Add(transfer);
            await _db.SaveChangesAsync();

            int idx = 1;
            foreach (var item in request.Details)
            {
                var srcBatch = batches[item.InventoryBatchId];
                srcBatch.RemainingQuantity -= item.Quantity;

                var dstBatchCode = $"{srcBatch.BatchCode}-CK{transfer.Id}-{idx++}";
                var dstBatch = new InventoryBatch
                {
                    BatchCode = dstBatchCode,
                    Barcode = srcBatch.Barcode,
                    WarehouseId = request.DestinationWarehouseId,
                    ProductId = srcBatch.ProductId,
                    ImportPrice = srcBatch.ImportPrice,
                    SalePrice = srcBatch.SalePrice,
                    InitialQuantity = item.Quantity,
                    RemainingQuantity = item.Quantity,
                    ImportDate = srcBatch.ImportDate,
                    ExpiryDate = srcBatch.ExpiryDate
                };
                _db.InventoryBatches.Add(dstBatch);
                await _db.SaveChangesAsync();

                _db.StockTransferDetails.Add(new StockTransferDetail
                {
                    StockTransferId = transfer.Id,
                    ProductId = srcBatch.ProductId,
                    SourceBatchId = srcBatch.Id,
                    DestinationBatchId = dstBatch.Id,
                    Quantity = item.Quantity
                });

                _db.StockCardEntries.AddRange(
                    new StockCardEntry
                    {
                        WarehouseId = request.SourceWarehouseId,
                        ProductId = srcBatch.ProductId,
                        InventoryBatchId = srcBatch.Id,
                        BatchCode = srcBatch.BatchCode,
                        TransactionType = StockCardTransactionTypes.TransferOut,
                        ReferenceCode = code,
                        QuantityChange = -item.Quantity,
                        BalanceAfter = srcBatch.RemainingQuantity,
                        Note = $"Chuyển sang {dstWh.Name}",
                        CreatedByUserId = userId,
                        CreatedAt = transferDate
                    },
                    new StockCardEntry
                    {
                        WarehouseId = request.DestinationWarehouseId,
                        ProductId = srcBatch.ProductId,
                        InventoryBatchId = dstBatch.Id,
                        BatchCode = dstBatch.BatchCode,
                        TransactionType = StockCardTransactionTypes.TransferIn,
                        ReferenceCode = code,
                        QuantityChange = item.Quantity,
                        BalanceAfter = dstBatch.RemainingQuantity,
                        Note = $"Nhận chuyển kho từ {srcWh.Name}",
                        CreatedByUserId = userId,
                        CreatedAt = transferDate
                    }
                );
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { transfer.Id, transfer.Code });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi chuyển kho nội bộ (SourceWarehouseId={SourceWarehouseId}, DestinationWarehouseId={DestinationWarehouseId})",
                request.SourceWarehouseId, request.DestinationWarehouseId);
            return StatusCode(500, new { message = "Lỗi chuyển kho nội bộ. Vui lòng thử lại sau." });
        }
    }
}
