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
            .Include(r => r.Refund)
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
                r.DebtReductionAmount,
                r.RefundAmount,
                r.RefundStatus,
                RefundCode = r.Refund != null ? r.Refund.Code : null,
                RefundDate = r.Refund != null ? (DateTime?)r.Refund.RefundDate : null,
                RefundPaymentMethod = r.Refund != null ? r.Refund.PaymentMethod : null,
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

    [HttpGet("refunds")]
    public async Task<IActionResult> GetRefunds(
        [FromQuery] string? targetType = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.ReturnRefunds
            .Include(r => r.StockReturn)
            .Include(r => r.Customer)
            .Include(r => r.Supplier)
            .Include(r => r.StockOut)
            .Include(r => r.StockIn)
            .Include(r => r.User)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(targetType))
            query = query.Where(r => r.TargetType == targetType);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(r =>
                r.Code.ToLower().Contains(term) ||
                r.StockReturn.Code.ToLower().Contains(term) ||
                (r.Note != null && r.Note.ToLower().Contains(term)) ||
                (r.Customer != null && r.Customer.Name.ToLower().Contains(term)) ||
                (r.Supplier != null && r.Supplier.Name.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var list = await query
            .OrderByDescending(r => r.RefundDate)
            .ThenByDescending(r => r.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .Select(r => new
            {
                r.Id,
                r.Code,
                r.TargetType,
                r.StockReturnId,
                StockReturnCode = r.StockReturn.Code,
                InvoiceCode = r.StockOut != null ? r.StockOut.Code : (r.StockIn != null ? r.StockIn.Code : null),
                PartnerName = r.TargetType == PaymentTargetTypes.Customer ? r.Customer!.Name : r.Supplier!.Name,
                r.Amount,
                r.RefundDate,
                r.PaymentMethod,
                r.Note,
                CreatedBy = r.User.FullName
            })
            .ToListAsync();

        return Ok(new PagedResult<object>(list.Cast<object>().ToList(), totalCount, pNum, pSize));
    }

    [HttpPost("sales-return")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> CreateSalesReturn([FromBody] CreateSalesReturnRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var returnDate = request.ReturnDate ?? DateTime.UtcNow;

        var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, returnDate);
        if (periodErr != null) return BadRequest(new { message = periodErr });

        var hasRefundMethod = !string.IsNullOrWhiteSpace(request.RefundMethod);
        if (hasRefundMethod && request.RefundMethod is not ("Cash" or "BankTransfer"))
            return BadRequest(new { message = "Phương thức hoàn tiền phải là Cash hoặc BankTransfer." });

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
                ReturnDate = returnDate,
                Reason = request.Reason?.Trim()
            };

            foreach (var item in request.Details)
            {
                var origDetail = stockOut.Details.FirstOrDefault(d => d.InventoryBatchId == item.InventoryBatchId);
                if (origDetail == null)
                    return BadRequest(new { message = "Lô hàng không thuộc phiếu xuất đã chọn." });

                var alreadyReturned = (await _db.StockReturnDetails
                    .Where(d => d.StockReturn.StockOutId == stockOut.Id && d.InventoryBatchId == item.InventoryBatchId)
                    .Select(d => d.Quantity)
                    .ToListAsync()).Sum();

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
                    CreatedByUserId = userId,
                    CreatedAt = returnDate
                });
            }

            var pendingRefunds = (await _db.StockReturns
                .Where(r => r.StockOutId == stockOut.Id && r.RefundStatus == RefundStatus.Pending)
                .Select(r => r.RefundAmount)
                .ToListAsync()).Sum();

            var outstanding = Math.Max(0m, stockOut.TotalAmount - stockOut.PaidAmount - stockOut.ReturnedAmount + stockOut.RefundedAmount + pendingRefunds);
            var debtReduction = Math.Min(totalAmount, outstanding);
            var refundNeeded = totalAmount - debtReduction;
            var maxRefundable = Math.Max(0m, stockOut.PaidAmount - stockOut.RefundedAmount - pendingRefunds);

            if (refundNeeded > 0)
            {
                if (!request.AllowRefund && !hasRefundMethod)
                    return BadRequest(new { message = "Giá trị trả vượt dư nợ của phiếu. Cần xử lý hoàn tiền hoặc chọn lập phiếu hoàn tiền cho phần đã thanh toán." });

                if (refundNeeded > maxRefundable)
                    return BadRequest(new { message = $"Số tiền hoàn ({refundNeeded:N0}) vượt quá số tiền đã thanh toán còn có thể hoàn ({maxRefundable:N0})." });

                if (hasRefundMethod && User.IsInRole(UserRoles.Warehouse))
                    return StatusCode(403, new { message = "Thủ kho không được phép lập phiếu hoàn tiền trực tiếp. Hãy chọn tạo phiếu trả chờ hoàn tiền để Kế toán hoặc Admin xử lý." });
            }

            stockReturn.TotalAmount = totalAmount;
            stockReturn.DebtReductionAmount = debtReduction;
            stockReturn.RefundAmount = refundNeeded;
            stockReturn.RefundStatus = refundNeeded == 0
                ? RefundStatus.None
                : (hasRefundMethod ? RefundStatus.Refunded : RefundStatus.Pending);

            stockOut.ReturnedAmount += totalAmount;
            _db.StockReturns.Add(stockReturn);
            await _db.SaveChangesAsync();

            ReturnRefund? refund = null;
            if (refundNeeded > 0 && hasRefundMethod)
            {
                refund = new ReturnRefund
                {
                    Code = $"HT-KH-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
                    TargetType = PaymentTargetTypes.Customer,
                    StockReturnId = stockReturn.Id,
                    CustomerId = stockOut.CustomerId,
                    StockOutId = stockOut.Id,
                    Amount = refundNeeded,
                    RefundDate = returnDate,
                    PaymentMethod = request.RefundMethod!,
                    Note = string.IsNullOrWhiteSpace(request.RefundNote)
                        ? $"Hoàn tiền trả hàng {code} (phiếu {stockOut.Code})"
                        : request.RefundNote.Trim(),
                    UserId = userId
                };
                stockOut.RefundedAmount += refundNeeded;
                _db.ReturnRefunds.Add(refund);
                await _db.SaveChangesAsync();

                DebtLedgerService.AppendCustomerEntry(
                    _db, stockOut.Customer, DebtLedgerEntryTypes.SalesRefund, refund.Code,
                    debitAmount: refundNeeded, creditAmount: 0, entryDate: returnDate, userId: userId,
                    note: refund.Note, stockOutId: stockOut.Id, stockReturnId: stockReturn.Id, returnRefundId: refund.Id);

                DebtLedgerService.AppendCustomerEntry(
                    _db, stockOut.Customer, DebtLedgerEntryTypes.SalesReturn, code,
                    debitAmount: 0, creditAmount: totalAmount, entryDate: returnDate, userId: userId,
                    note: $"Khách trả hàng từ phiếu {stockOut.Code}", stockOutId: stockOut.Id, stockReturnId: stockReturn.Id);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "CREATE_RETURN_REFUND",
                    EntityType = "ReturnRefund",
                    EntityId = refund.Code,
                    Details = $"Hoàn tiền KH {refundNeeded:N0} cho phiếu trả {code}",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });
            }
            else if (debtReduction > 0)
            {
                DebtLedgerService.AppendCustomerEntry(
                    _db, stockOut.Customer, DebtLedgerEntryTypes.SalesReturn, code,
                    debitAmount: 0, creditAmount: debtReduction, entryDate: returnDate, userId: userId,
                    note: refundNeeded > 0
                        ? $"Khách trả hàng từ phiếu {stockOut.Code} (cấn trừ nợ {debtReduction:N0}, chờ hoàn tiền {refundNeeded:N0})"
                        : $"Khách trả hàng từ phiếu {stockOut.Code}",
                    stockOutId: stockOut.Id, stockReturnId: stockReturn.Id);
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new
            {
                stockReturn.Id,
                stockReturn.Code,
                stockReturn.TotalAmount,
                stockReturn.DebtReductionAmount,
                stockReturn.RefundAmount,
                stockReturn.RefundStatus,
                RefundId = refund?.Id,
                RefundCode = refund?.Code
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync();
            _logger.LogWarning(ex, "Xung đột dữ liệu khi lập phiếu khách trả hàng (StockOutId={StockOutId})", request.StockOutId);
            return Conflict(new { message = "Xung đột dữ liệu hoặc phiếu hoàn tiền đã tồn tại. Vui lòng tải lại và thử lại." });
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
        var returnDate = request.ReturnDate ?? DateTime.UtcNow;

        var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, returnDate);
        if (periodErr != null) return BadRequest(new { message = periodErr });

        var hasRefundMethod = !string.IsNullOrWhiteSpace(request.RefundMethod);
        if (hasRefundMethod && request.RefundMethod is not ("Cash" or "BankTransfer"))
            return BadRequest(new { message = "Phương thức hoàn tiền phải là Cash hoặc BankTransfer." });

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
                ReturnDate = returnDate,
                Reason = request.Reason?.Trim()
            };

            foreach (var item in request.Details)
            {
                var origDetail = stockIn.Details.FirstOrDefault(d => d.InventoryBatchId == item.InventoryBatchId);
                if (origDetail == null)
                    return BadRequest(new { message = "Lô hàng không thuộc phiếu nhập đã chọn." });

                var alreadyReturned = (await _db.StockReturnDetails
                    .Where(d => d.StockReturn.StockInId == stockIn.Id && d.InventoryBatchId == item.InventoryBatchId)
                    .Select(d => d.Quantity)
                    .ToListAsync()).Sum();

                if (alreadyReturned + item.Quantity > origDetail.Quantity)
                    return BadRequest(new { message = $"Số lượng trả vượt quá số lượng đã nhập còn lại của lô '{origDetail.InventoryBatch.BatchCode}'." });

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
                    CreatedByUserId = userId,
                    CreatedAt = returnDate
                });
            }

            var pendingRefunds = (await _db.StockReturns
                .Where(r => r.StockInId == stockIn.Id && r.RefundStatus == RefundStatus.Pending)
                .Select(r => r.RefundAmount)
                .ToListAsync()).Sum();

            var outstanding = Math.Max(0m, stockIn.TotalAmount - stockIn.PaidAmount - stockIn.ReturnedAmount + stockIn.RefundedAmount + pendingRefunds);
            var debtReduction = Math.Min(totalAmount, outstanding);
            var refundNeeded = totalAmount - debtReduction;
            var maxRefundable = Math.Max(0m, stockIn.PaidAmount - stockIn.RefundedAmount - pendingRefunds);

            if (refundNeeded > 0)
            {
                if (!request.AllowRefund && !hasRefundMethod)
                    return BadRequest(new { message = "Giá trị trả vượt dư nợ của phiếu. Cần xử lý hoàn tiền hoặc chọn lập phiếu hoàn tiền cho phần đã thanh toán." });

                if (refundNeeded > maxRefundable)
                    return BadRequest(new { message = $"Số tiền hoàn ({refundNeeded:N0}) vượt quá số tiền đã thanh toán còn có thể hoàn ({maxRefundable:N0})." });

                if (hasRefundMethod && User.IsInRole(UserRoles.Warehouse))
                    return StatusCode(403, new { message = "Thủ kho không được phép lập phiếu hoàn tiền trực tiếp. Hãy chọn tạo phiếu trả chờ hoàn tiền để Kế toán hoặc Admin xử lý." });
            }

            stockReturn.TotalAmount = totalAmount;
            stockReturn.DebtReductionAmount = debtReduction;
            stockReturn.RefundAmount = refundNeeded;
            stockReturn.RefundStatus = refundNeeded == 0
                ? RefundStatus.None
                : (hasRefundMethod ? RefundStatus.Refunded : RefundStatus.Pending);

            stockIn.ReturnedAmount += totalAmount;
            _db.StockReturns.Add(stockReturn);
            await _db.SaveChangesAsync();

            ReturnRefund? refund = null;
            if (refundNeeded > 0 && hasRefundMethod)
            {
                refund = new ReturnRefund
                {
                    Code = $"HT-NCC-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
                    TargetType = PaymentTargetTypes.Supplier,
                    StockReturnId = stockReturn.Id,
                    SupplierId = stockIn.SupplierId,
                    StockInId = stockIn.Id,
                    Amount = refundNeeded,
                    RefundDate = returnDate,
                    PaymentMethod = request.RefundMethod!,
                    Note = string.IsNullOrWhiteSpace(request.RefundNote)
                        ? $"Nhận hoàn tiền trả hàng NCC {code} (phiếu {stockIn.Code})"
                        : request.RefundNote.Trim(),
                    UserId = userId
                };
                stockIn.RefundedAmount += refundNeeded;
                _db.ReturnRefunds.Add(refund);
                await _db.SaveChangesAsync();

                DebtLedgerService.AppendSupplierEntry(
                    _db, stockIn.Supplier, DebtLedgerEntryTypes.PurchaseRefund, refund.Code,
                    debitAmount: refundNeeded, creditAmount: 0, entryDate: returnDate, userId: userId,
                    note: refund.Note, stockInId: stockIn.Id, stockReturnId: stockReturn.Id, returnRefundId: refund.Id);

                DebtLedgerService.AppendSupplierEntry(
                    _db, stockIn.Supplier, DebtLedgerEntryTypes.PurchaseReturn, code,
                    debitAmount: 0, creditAmount: totalAmount, entryDate: returnDate, userId: userId,
                    note: $"Trả hàng NCC từ phiếu {stockIn.Code}", stockInId: stockIn.Id, stockReturnId: stockReturn.Id);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "CREATE_RETURN_REFUND",
                    EntityType = "ReturnRefund",
                    EntityId = refund.Code,
                    Details = $"Nhận hoàn tiền NCC {refundNeeded:N0} cho phiếu trả {code}",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });
            }
            else if (debtReduction > 0)
            {
                DebtLedgerService.AppendSupplierEntry(
                    _db, stockIn.Supplier, DebtLedgerEntryTypes.PurchaseReturn, code,
                    debitAmount: 0, creditAmount: debtReduction, entryDate: returnDate, userId: userId,
                    note: refundNeeded > 0
                        ? $"Trả hàng NCC từ phiếu {stockIn.Code} (cấn trừ nợ {debtReduction:N0}, chờ hoàn tiền {refundNeeded:N0})"
                        : $"Trả hàng NCC từ phiếu {stockIn.Code}",
                    stockInId: stockIn.Id, stockReturnId: stockReturn.Id);
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new
            {
                stockReturn.Id,
                stockReturn.Code,
                stockReturn.TotalAmount,
                stockReturn.DebtReductionAmount,
                stockReturn.RefundAmount,
                stockReturn.RefundStatus,
                RefundId = refund?.Id,
                RefundCode = refund?.Code
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync();
            _logger.LogWarning(ex, "Xung đột dữ liệu khi lập phiếu trả hàng NCC (StockInId={StockInId})", request.StockInId);
            return Conflict(new { message = "Xung đột dữ liệu hoặc phiếu hoàn tiền đã tồn tại. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi lập phiếu trả hàng NCC (StockInId={StockInId})", request.StockInId);
            return StatusCode(500, new { message = "Lỗi khi lập phiếu trả hàng NCC. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("{id:int}/refund")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
    public async Task<IActionResult> CreateRefund(int id, [FromBody] CreateReturnRefundRequest request)
    {
        if (request.PaymentMethod is not ("Cash" or "BankTransfer"))
            return BadRequest(new { message = "Phương thức hoàn tiền phải là Cash hoặc BankTransfer." });

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var refundDate = request.RefundDate ?? DateTime.UtcNow;

        var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, refundDate);
        if (periodErr != null) return BadRequest(new { message = periodErr });

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var stockReturn = await _db.StockReturns
                .Include(r => r.Refund)
                .Include(r => r.Customer)
                .Include(r => r.Supplier)
                .Include(r => r.StockOut)
                .Include(r => r.StockIn)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (stockReturn == null)
                return NotFound(new { message = "Phiếu trả hàng không tồn tại." });

            if (stockReturn.RefundStatus == RefundStatus.Refunded ||
                stockReturn.Refund != null ||
                await _db.ReturnRefunds.AnyAsync(r => r.StockReturnId == id))
            {
                return BadRequest(new { message = "Phiếu trả hàng này đã được hoàn tiền trước đó." });
            }

            if (stockReturn.RefundStatus != RefundStatus.Pending || stockReturn.RefundAmount <= 0)
            {
                return BadRequest(new { message = "Phiếu trả hàng này không có khoản cần hoàn tiền." });
            }

            var amount = stockReturn.RefundAmount;

            if (stockReturn.ReturnType == ReturnTypes.SalesReturn)
            {
                if (stockReturn.StockOut == null || stockReturn.Customer == null)
                    return BadRequest(new { message = "Phiếu trả không gắn với phiếu xuất hợp lệ." });

                var maxRefundable = Math.Max(0m, stockReturn.StockOut.PaidAmount - stockReturn.StockOut.RefundedAmount);
                if (amount > maxRefundable)
                    return BadRequest(new { message = $"Số tiền hoàn ({amount:N0}) vượt quá số tiền đã thanh toán còn lại của phiếu {stockReturn.StockOut.Code} ({maxRefundable:N0})." });

                var refund = new ReturnRefund
                {
                    Code = $"HT-KH-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
                    TargetType = PaymentTargetTypes.Customer,
                    StockReturnId = stockReturn.Id,
                    CustomerId = stockReturn.CustomerId,
                    StockOutId = stockReturn.StockOutId,
                    Amount = amount,
                    RefundDate = refundDate,
                    PaymentMethod = request.PaymentMethod,
                    Note = string.IsNullOrWhiteSpace(request.Note)
                        ? $"Hoàn tiền khách trả hàng {stockReturn.Code} (phiếu {stockReturn.StockOut.Code})"
                        : request.Note.Trim(),
                    UserId = userId
                };

                stockReturn.RefundStatus = RefundStatus.Refunded;
                stockReturn.StockOut.RefundedAmount += amount;
                _db.ReturnRefunds.Add(refund);
                await _db.SaveChangesAsync();

                DebtLedgerService.AppendCustomerEntry(
                    _db, stockReturn.Customer, DebtLedgerEntryTypes.SalesRefund, refund.Code,
                    debitAmount: amount, creditAmount: 0, entryDate: refundDate, userId: userId,
                    note: refund.Note, stockOutId: stockReturn.StockOutId, stockReturnId: stockReturn.Id, returnRefundId: refund.Id);

                DebtLedgerService.AppendCustomerEntry(
                    _db, stockReturn.Customer, DebtLedgerEntryTypes.SalesReturn, stockReturn.Code,
                    debitAmount: 0, creditAmount: amount, entryDate: refundDate, userId: userId,
                    note: $"Đối ứng phần đã thanh toán của phiếu trả {stockReturn.Code}",
                    stockOutId: stockReturn.StockOutId, stockReturnId: stockReturn.Id, returnRefundId: refund.Id);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "CREATE_RETURN_REFUND",
                    EntityType = "ReturnRefund",
                    EntityId = refund.Code,
                    Details = $"Hoàn tiền KH {amount:N0} cho phiếu trả {stockReturn.Code}",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });

                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                return Ok(new { refund.Id, refund.Code, refund.Amount, refund.RefundDate, refund.PaymentMethod, refund.TargetType });
            }
            else if (stockReturn.ReturnType == ReturnTypes.PurchaseReturn)
            {
                if (stockReturn.StockIn == null || stockReturn.Supplier == null)
                    return BadRequest(new { message = "Phiếu trả không gắn với phiếu nhập hợp lệ." });

                var maxRefundable = Math.Max(0m, stockReturn.StockIn.PaidAmount - stockReturn.StockIn.RefundedAmount);
                if (amount > maxRefundable)
                    return BadRequest(new { message = $"Số tiền hoàn ({amount:N0}) vượt quá số tiền đã thanh toán còn lại của phiếu {stockReturn.StockIn.Code} ({maxRefundable:N0})." });

                var refund = new ReturnRefund
                {
                    Code = $"HT-NCC-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
                    TargetType = PaymentTargetTypes.Supplier,
                    StockReturnId = stockReturn.Id,
                    SupplierId = stockReturn.SupplierId,
                    StockInId = stockReturn.StockInId,
                    Amount = amount,
                    RefundDate = refundDate,
                    PaymentMethod = request.PaymentMethod,
                    Note = string.IsNullOrWhiteSpace(request.Note)
                        ? $"Nhận hoàn tiền trả hàng NCC {stockReturn.Code} (phiếu {stockReturn.StockIn.Code})"
                        : request.Note.Trim(),
                    UserId = userId
                };

                stockReturn.RefundStatus = RefundStatus.Refunded;
                stockReturn.StockIn.RefundedAmount += amount;
                _db.ReturnRefunds.Add(refund);
                await _db.SaveChangesAsync();

                DebtLedgerService.AppendSupplierEntry(
                    _db, stockReturn.Supplier, DebtLedgerEntryTypes.PurchaseRefund, refund.Code,
                    debitAmount: amount, creditAmount: 0, entryDate: refundDate, userId: userId,
                    note: refund.Note, stockInId: stockReturn.StockInId, stockReturnId: stockReturn.Id, returnRefundId: refund.Id);

                DebtLedgerService.AppendSupplierEntry(
                    _db, stockReturn.Supplier, DebtLedgerEntryTypes.PurchaseReturn, stockReturn.Code,
                    debitAmount: 0, creditAmount: amount, entryDate: refundDate, userId: userId,
                    note: $"Đối ứng phần đã thanh toán của phiếu trả {stockReturn.Code}",
                    stockInId: stockReturn.StockInId, stockReturnId: stockReturn.Id, returnRefundId: refund.Id);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "CREATE_RETURN_REFUND",
                    EntityType = "ReturnRefund",
                    EntityId = refund.Code,
                    Details = $"Nhận hoàn tiền NCC {amount:N0} cho phiếu trả {stockReturn.Code}",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });

                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                return Ok(new { refund.Id, refund.Code, refund.Amount, refund.RefundDate, refund.PaymentMethod, refund.TargetType });
            }

            return BadRequest(new { message = "Loại phiếu trả hàng không hợp lệ." });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu trả hàng hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (DbUpdateException ex)
        {
            await tx.RollbackAsync();
            _logger.LogWarning(ex, "Xung đột hoàn tiền trùng lặp (StockReturnId={StockReturnId})", id);
            return Conflict(new { message = "Phiếu trả hàng này đã được hoàn tiền bởi giao dịch khác." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi lập phiếu hoàn tiền (StockReturnId={StockReturnId})", id);
            return StatusCode(500, new { message = "Lỗi khi lập phiếu hoàn tiền. Vui lòng thử lại sau." });
        }
    }
}
