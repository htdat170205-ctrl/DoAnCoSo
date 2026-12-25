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
public class StockReturnsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<StockReturnsController> _logger;
    public StockReturnsController(AppDbContext db, ILogger<StockReturnsController> logger)
    {
        _db = db;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? returnType = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.StockReturns
            .Include(r => r.Warehouse)
            .Include(r => r.Customer)
            .Include(r => r.Supplier)
            .Include(r => r.User)
            .Include(r => r.Details).ThenInclude(d => d.Product)
            .Include(r => r.Details).ThenInclude(d => d.InventoryBatch)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(returnType))
            query = query.Where(r => r.ReturnType == returnType);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(r =>
                r.Code.ToLower().Contains(term) ||
                (r.Reason != null && r.Reason.ToLower().Contains(term)) ||
                (r.Customer != null && r.Customer.Name.ToLower().Contains(term)) ||
                (r.Supplier != null && r.Supplier.Name.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var list = await query
            .OrderByDescending(r => r.ReturnDate)
            .ThenByDescending(r => r.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .Select(r => new
            {
                r.Id,
                r.Code,
                r.ReturnType,
                WarehouseName = r.Warehouse.Name,
                PartnerName = r.ReturnType == ReturnTypes.SalesReturn ? r.Customer!.Name : r.Supplier!.Name,
                r.TotalAmount,
                r.Reason,
                r.ReturnDate,
                CreatedBy = r.User.FullName,
                Details = r.Details.Select(d => new
                {
                    d.Id,
                    ProductSku = d.Product.Sku,
                    ProductName = d.Product.Name,
                    BatchCode = d.InventoryBatch.BatchCode,
                    d.Quantity,
                    d.UnitPrice,
                    d.TotalPrice
                })
            })
            .ToListAsync();

        return Ok(new PagedResult<object>(list.Cast<object>().ToList(), totalCount, pNum, pSize));
    }

    [HttpPost("sales-return")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> CreateSalesReturn([FromBody] CreateSalesReturnRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var stockOut = await _db.StockOuts
                .Include(s => s.Customer)
                .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
                .FirstOrDefaultAsync(s => s.Id == request.StockOutId);

            if (stockOut == null) return NotFound(new { message = "Phiếu xuất không tồn tại." });
            if (stockOut.Status != VoucherStatus.Confirmed)
                return BadRequest(new { message = "Không thể trả hàng từ phiếu xuất đã hủy." });

            if (request.Details.Select(d => d.InventoryBatchId).Distinct().Count() != request.Details.Count)
                return BadRequest(new { message = "Mỗi lô chỉ được xuất hiện một lần trong phiếu trả." });
            var totalAmount = 0m;
            var code = $"TH-KH-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}";
            var stockReturn = new StockReturn
            {
                Code = code,
                ReturnType = ReturnTypes.SalesReturn,
                WarehouseId = stockOut.WarehouseId,
                CustomerId = stockOut.CustomerId,
                StockOutId = stockOut.Id,
                UserId = userId,
                Reason = request.Reason?.Trim()
            };

            foreach (var item in request.Details)
            {
                var origDetail = stockOut.Details.FirstOrDefault(d => d.InventoryBatchId == item.InventoryBatchId);
                if (origDetail == null)
                    return BadRequest(new { message = "Lô hàng không thuộc phiếu xuất đã chọn." });

                var alreadyReturned = await _db.StockReturnDetails
                    .Where(d => d.StockReturn.StockOutId == stockOut.Id && d.InventoryBatchId == item.InventoryBatchId)
                    .SumAsync(d => (decimal?)d.Quantity) ?? 0m;

                if (alreadyReturned + item.Quantity > origDetail.Quantity)
                    return BadRequest(new { message = $"Số lượng trả vượt quá số lượng đã xuất còn lại của lô '{origDetail.InventoryBatch.BatchCode}'." });

                var batch = origDetail.InventoryBatch;
                batch.RemainingQuantity += item.Quantity;

                if (item.UnitPrice > 0 && item.UnitPrice != origDetail.UnitPrice)
                    return BadRequest(new { message = "Giá trả phải bằng đơn giá phiếu xuất gốc." });
                var price = origDetail.UnitPrice;
                var lineTotal = item.Quantity * price;
                totalAmount += lineTotal;

                stockReturn.Details.Add(new StockReturnDetail
                {
                    ProductId = batch.ProductId,
                    InventoryBatchId = batch.Id,
                    Quantity = item.Quantity,
                    UnitPrice = price,
                    TotalPrice = lineTotal
                });

                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = stockOut.WarehouseId,
                    ProductId = batch.ProductId,
                    InventoryBatchId = batch.Id,
                    BatchCode = batch.BatchCode,
                    TransactionType = StockCardTransactionTypes.SalesReturn,
                    ReferenceCode = code,
                    QuantityChange = item.Quantity,
                    BalanceAfter = batch.RemainingQuantity,
                    Note = $"Khách {stockOut.Customer.Name} trả hàng ({stockOut.Code})",
                    CreatedByUserId = userId
                });
            }

            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, DateTime.UtcNow);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            var outstanding = Math.Max(0, stockOut.TotalAmount - stockOut.PaidAmount - stockOut.ReturnedAmount);
            if (totalAmount > outstanding)
                return BadRequest(new { message = "Giá trị trả vượt dư nợ của phiếu. Cần xử lý hoàn tiền hoặc ghi có trước khi trả phần đã thanh toán." });
            stockReturn.TotalAmount = totalAmount;
            stockOut.ReturnedAmount += totalAmount;
            _db.StockReturns.Add(stockReturn);
            await _db.SaveChangesAsync();

            DebtLedgerService.AppendCustomerEntry(
                _db, stockOut.Customer, DebtLedgerEntryTypes.SalesReturn, code,
                debitAmount: 0, creditAmount: totalAmount, entryDate: stockReturn.ReturnDate, userId: userId,
                note: $"Khách trả hàng từ phiếu {stockOut.Code}", stockOutId: stockOut.Id, stockReturnId: stockReturn.Id);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { stockReturn.Id, stockReturn.Code, stockReturn.TotalAmount });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi lập phiếu khách trả hàng (StockOutId={StockOutId})", request.StockOutId);
            return StatusCode(500, new { message = "Lỗi khi lập phiếu khách trả hàng. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("purchase-return")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> CreatePurchaseReturn([FromBody] CreatePurchaseReturnRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var stockIn = await _db.StockIns
                .Include(s => s.Supplier)
                .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
                .FirstOrDefaultAsync(s => s.Id == request.StockInId);

            if (stockIn == null) return NotFound(new { message = "Phiếu nhập không tồn tại." });
            if (stockIn.Status == VoucherStatus.Cancelled)
                return BadRequest(new { message = "Không thể trả hàng từ phiếu nhập đã hủy." });

            if (request.Details.Select(d => d.InventoryBatchId).Distinct().Count() != request.Details.Count)
                return BadRequest(new { message = "Mỗi lô chỉ được xuất hiện một lần trong phiếu trả." });
            var totalAmount = 0m;
            var code = $"TH-NCC-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}";
            var stockReturn = new StockReturn
            {
                Code = code,
                ReturnType = ReturnTypes.PurchaseReturn,
                WarehouseId = stockIn.WarehouseId,
                SupplierId = stockIn.SupplierId,
                StockInId = stockIn.Id,
                UserId = userId,
                Reason = request.Reason?.Trim()
            };

            foreach (var item in request.Details)
            {
                var origDetail = stockIn.Details.FirstOrDefault(d => d.InventoryBatchId == item.InventoryBatchId);
                if (origDetail == null)
                    return BadRequest(new { message = "Lô hàng không thuộc phiếu nhập đã chọn." });

                var batch = origDetail.InventoryBatch;
                if (batch.AvailableQuantity < item.Quantity)
                    return BadRequest(new { message = $"Lô '{batch.BatchCode}' không đủ tồn khả dụng để trả NCC (Khả dụng: {batch.AvailableQuantity}, Trả: {item.Quantity})." });

                batch.RemainingQuantity -= item.Quantity;

                if (item.UnitPrice > 0 && item.UnitPrice != origDetail.ImportPrice)
                    return BadRequest(new { message = "Giá trả phải bằng đơn giá phiếu nhập gốc." });
                var price = origDetail.ImportPrice;
                var lineTotal = item.Quantity * price;
                totalAmount += lineTotal;

                stockReturn.Details.Add(new StockReturnDetail
                {
                    ProductId = batch.ProductId,
                    InventoryBatchId = batch.Id,
                    Quantity = item.Quantity,
                    UnitPrice = price,
                    TotalPrice = lineTotal
                });

                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = stockIn.WarehouseId,
                    ProductId = batch.ProductId,
                    InventoryBatchId = batch.Id,
                    BatchCode = batch.BatchCode,
                    TransactionType = StockCardTransactionTypes.PurchaseReturn,
                    ReferenceCode = code,
                    QuantityChange = -item.Quantity,
                    BalanceAfter = batch.RemainingQuantity,
                    Note = $"Trả hàng cho NCC {stockIn.Supplier.Name} ({stockIn.Code})",
                    CreatedByUserId = userId
                });
            }

            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, DateTime.UtcNow);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            var outstanding = Math.Max(0, stockIn.TotalAmount - stockIn.PaidAmount - stockIn.ReturnedAmount);
            if (totalAmount > outstanding)
                return BadRequest(new { message = "Giá trị trả vượt dư nợ của phiếu. Cần xử lý hoàn tiền hoặc ghi có trước khi trả phần đã thanh toán." });
            stockReturn.TotalAmount = totalAmount;
            stockIn.ReturnedAmount += totalAmount;
            _db.StockReturns.Add(stockReturn);
            await _db.SaveChangesAsync();

            DebtLedgerService.AppendSupplierEntry(
                _db, stockIn.Supplier, DebtLedgerEntryTypes.PurchaseReturn, code,
                debitAmount: 0, creditAmount: totalAmount, entryDate: stockReturn.ReturnDate, userId: userId,
                note: $"Trả hàng NCC từ phiếu {stockIn.Code}", stockInId: stockIn.Id, stockReturnId: stockReturn.Id);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { stockReturn.Id, stockReturn.Code, stockReturn.TotalAmount });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi lập phiếu trả hàng NCC (StockInId={StockInId})", request.StockInId);
            return StatusCode(500, new { message = "Lỗi khi lập phiếu trả hàng NCC. Vui lòng thử lại sau." });
        }
    }
}
