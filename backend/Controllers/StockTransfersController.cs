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
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.StockTransfers
            .Include(t => t.SourceWarehouse)
            .Include(t => t.DestinationWarehouse)
            .Include(t => t.User)
            .Include(t => t.ReceivedByUser)
            .Include(t => t.CancelledByUser)
            .Include(t => t.Details).ThenInclude(d => d.Product)
            .Include(t => t.Details).ThenInclude(d => d.SourceBatch)
            .Include(t => t.Details).ThenInclude(d => d.DestinationBatch)
            .AsQueryable();

        if (warehouseId.HasValue)
            query = query.Where(t => t.SourceWarehouseId == warehouseId.Value || t.DestinationWarehouseId == warehouseId.Value);

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(t => t.Status == status);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(t =>
                t.Code.ToLower().Contains(term) ||
                t.SourceWarehouse.Name.ToLower().Contains(term) ||
                t.DestinationWarehouse.Name.ToLower().Contains(term) ||
                (t.Note != null && t.Note.ToLower().Contains(term)) ||
                (t.CancellationReason != null && t.CancellationReason.ToLower().Contains(term)));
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
                t.Status,
                t.SourceWarehouseId,
                SourceWarehouseName = t.SourceWarehouse.Name,
                t.DestinationWarehouseId,
                DestinationWarehouseName = t.DestinationWarehouse.Name,
                CreatedBy = t.User.FullName,
                ReceivedBy = t.ReceivedByUser != null ? t.ReceivedByUser.FullName : null,
                t.ReceivedAt,
                CancelledBy = t.CancelledByUser != null ? t.CancelledByUser.FullName : null,
                t.CancelledAt,
                t.CancellationReason,
                t.TransferDate,
                t.Note,
                Details = t.Details.Select(d => new
                {
                    d.Id,
                    ProductSku = d.Product.Sku,
                    ProductName = d.Product.Name,
                    SourceBatchCode = d.SourceBatch.BatchCode,
                    DestinationBatchCode = d.DestinationBatch != null ? d.DestinationBatch.BatchCode : null,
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
                Status = StockTransferStatus.InTransit,
                SourceWarehouseId = request.SourceWarehouseId,
                DestinationWarehouseId = request.DestinationWarehouseId,
                UserId = userId,
                TransferDate = transferDate,
                Note = request.Note?.Trim()
            };
            _db.StockTransfers.Add(transfer);
            await _db.SaveChangesAsync();

            foreach (var item in request.Details)
            {
                var srcBatch = batches[item.InventoryBatchId];
                srcBatch.RemainingQuantity -= item.Quantity;

                _db.StockTransferDetails.Add(new StockTransferDetail
                {
                    StockTransferId = transfer.Id,
                    ProductId = srcBatch.ProductId,
                    SourceBatchId = srcBatch.Id,
                    DestinationBatchId = null,
                    Quantity = item.Quantity
                });

                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = request.SourceWarehouseId,
                    ProductId = srcBatch.ProductId,
                    InventoryBatchId = srcBatch.Id,
                    BatchCode = srcBatch.BatchCode,
                    TransactionType = StockCardTransactionTypes.TransferOut,
                    ReferenceCode = code,
                    QuantityChange = -item.Quantity,
                    BalanceAfter = srcBatch.RemainingQuantity,
                    Note = $"Xuất chuyển kho sang {dstWh.Name} (Đang chuyển)",
                    CreatedByUserId = userId,
                    CreatedAt = transferDate
                });
            }

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CREATE_STOCK_TRANSFER",
                EntityType = "StockTransfer",
                EntityId = transfer.Code,
                Details = $"Lập phiếu chuyển kho {transfer.Code} từ {srcWh.Name} sang {dstWh.Name} (Đang chuyển). Ghi chú: {transfer.Note ?? "-"}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { transfer.Id, transfer.Code, transfer.Status });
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

    [HttpPost("{id:int}/receive")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Receive(int id)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var transfer = await _db.StockTransfers
                .Include(t => t.SourceWarehouse)
                .Include(t => t.DestinationWarehouse)
                .Include(t => t.Details).ThenInclude(d => d.SourceBatch)
                .FirstOrDefaultAsync(t => t.Id == id);

            if (transfer == null) return NotFound(new { message = "Phiếu chuyển kho không tồn tại." });
            if (transfer.Status != StockTransferStatus.InTransit)
                return BadRequest(new { message = "Chỉ có thể xác nhận nhận hàng cho phiếu đang chuyển." });

            var receivedAt = _timeProvider.GetUtcNow().UtcDateTime;
            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, receivedAt);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            int idx = 1;
            foreach (var detail in transfer.Details)
            {
                var srcBatch = detail.SourceBatch;
                var dstBatchCode = $"{srcBatch.BatchCode}-CK{transfer.Id}-{idx++}";
                var dstBatch = new InventoryBatch
                {
                    BatchCode = dstBatchCode,
                    Barcode = srcBatch.Barcode,
                    WarehouseId = transfer.DestinationWarehouseId,
                    ProductId = srcBatch.ProductId,
                    ImportPrice = srcBatch.ImportPrice,
                    SalePrice = srcBatch.SalePrice,
                    InitialQuantity = detail.Quantity,
                    RemainingQuantity = detail.Quantity,
                    ImportDate = srcBatch.ImportDate,
                    ManufactureDate = srcBatch.ManufactureDate,
                    ExpiryDate = srcBatch.ExpiryDate
                };
                _db.InventoryBatches.Add(dstBatch);
                await _db.SaveChangesAsync();

                detail.DestinationBatchId = dstBatch.Id;

                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = transfer.DestinationWarehouseId,
                    ProductId = srcBatch.ProductId,
                    InventoryBatchId = dstBatch.Id,
                    BatchCode = dstBatch.BatchCode,
                    TransactionType = StockCardTransactionTypes.TransferIn,
                    ReferenceCode = transfer.Code,
                    QuantityChange = detail.Quantity,
                    BalanceAfter = dstBatch.RemainingQuantity,
                    Note = $"Nhận chuyển kho từ {transfer.SourceWarehouse.Name}",
                    CreatedByUserId = userId,
                    CreatedAt = receivedAt
                });
            }

            transfer.Status = StockTransferStatus.Received;
            transfer.ReceivedByUserId = userId;
            transfer.ReceivedAt = receivedAt;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "RECEIVE_STOCK_TRANSFER",
                EntityType = "StockTransfer",
                EntityId = transfer.Code,
                Details = $"Xác nhận nhận hàng phiếu chuyển kho {transfer.Code} tại {transfer.DestinationWarehouse.Name}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { message = $"Đã xác nhận nhận hàng cho phiếu {transfer.Code}.", transfer.Id, transfer.Code, transfer.Status, transfer.ReceivedAt });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu chuyển kho đã được xử lý bởi giao dịch khác. Vui lòng tải lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi xác nhận nhận hàng chuyển kho (StockTransferId={TransferId})", id);
            return StatusCode(500, new { message = "Lỗi xác nhận nhận hàng chuyển kho. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Cancel(int id, [FromBody] ActionReasonRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "Vui lòng nhập lý do hủy phiếu chuyển kho." });

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var reason = request.Reason.Trim();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var transfer = await _db.StockTransfers
                .Include(t => t.SourceWarehouse)
                .Include(t => t.DestinationWarehouse)
                .Include(t => t.Details).ThenInclude(d => d.SourceBatch)
                .FirstOrDefaultAsync(t => t.Id == id);

            if (transfer == null) return NotFound(new { message = "Phiếu chuyển kho không tồn tại." });
            if (transfer.Status != StockTransferStatus.InTransit)
                return BadRequest(new { message = "Chỉ được hủy phiếu chuyển kho khi chưa nhận hàng." });

            var cancelledAt = _timeProvider.GetUtcNow().UtcDateTime;
            var origPeriodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, transfer.TransferDate);
            if (origPeriodErr != null) return BadRequest(new { message = origPeriodErr });
            var nowPeriodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, cancelledAt);
            if (nowPeriodErr != null) return BadRequest(new { message = nowPeriodErr });

            foreach (var detail in transfer.Details)
            {
                var srcBatch = detail.SourceBatch;
                srcBatch.RemainingQuantity += detail.Quantity;

                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = transfer.SourceWarehouseId,
                    ProductId = srcBatch.ProductId,
                    InventoryBatchId = srcBatch.Id,
                    BatchCode = srcBatch.BatchCode,
                    TransactionType = StockCardTransactionTypes.TransferCancel,
                    ReferenceCode = transfer.Code,
                    QuantityChange = detail.Quantity,
                    BalanceAfter = srcBatch.RemainingQuantity,
                    Note = $"Hủy chuyển kho sang {transfer.DestinationWarehouse.Name}, hoàn tồn kho nguồn. Lý do: {reason}",
                    CreatedByUserId = userId,
                    CreatedAt = cancelledAt
                });
            }

            transfer.Status = StockTransferStatus.Cancelled;
            transfer.CancelledByUserId = userId;
            transfer.CancelledAt = cancelledAt;
            transfer.CancellationReason = reason;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CANCEL_STOCK_TRANSFER",
                EntityType = "StockTransfer",
                EntityId = transfer.Code,
                Details = $"Hủy phiếu chuyển kho {transfer.Code} và hoàn tồn về {transfer.SourceWarehouse.Name}. Lý do: {reason}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { message = $"Đã hủy phiếu chuyển kho {transfer.Code} và trả tồn về kho nguồn.", transfer.Id, transfer.Code, transfer.Status, transfer.CancellationReason });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu chuyển kho hoặc tồn kho đã thay đổi bởi giao dịch khác. Vui lòng tải lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi hủy phiếu chuyển kho (StockTransferId={TransferId})", id);
            return StatusCode(500, new { message = "Lỗi hủy phiếu chuyển kho. Vui lòng thử lại sau." });
        }
    }
}
