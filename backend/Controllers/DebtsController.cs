using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
public class DebtsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<DebtsController> _logger;
    public DebtsController(AppDbContext db, ILogger<DebtsController> logger)
    {
        _db = db;
        _logger = logger;
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary()
    {
        var now = DateTime.UtcNow;

        var customers = await _db.Customers.ToListAsync();
        var overdueStockOuts = await _db.StockOuts
            .Where(s => s.Status == VoucherStatus.Confirmed && s.DueDate.HasValue && s.DueDate.Value < now && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0)
            .ToListAsync();

        var suppliers = await _db.Suppliers.ToListAsync();
        var overdueStockIns = await _db.StockIns
            .Where(s => s.Status == VoucherStatus.Confirmed && s.DueDate.HasValue && s.DueDate.Value < now && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0)
            .ToListAsync();

        var receivables = customers.Select(c =>
        {
            var overdue = overdueStockOuts.Where(s => s.CustomerId == c.Id).ToList();
            return new
            {
                c.Id,
                c.Code,
                c.Name,
                c.Phone,
                c.DebtLimit,
                c.CurrentDebt,
                OverdueCount = overdue.Count,
                OverdueAmount = overdue.Sum(s => Math.Max(0, s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount))
            };
        });

        var payables = suppliers.Select(s =>
        {
            var overdue = overdueStockIns.Where(i => i.SupplierId == s.Id).ToList();
            return new
            {
                s.Id,
                s.Code,
                s.Name,
                s.Phone,
                s.DebtLimit,
                s.CurrentDebt,
                OverdueCount = overdue.Count,
                OverdueAmount = overdue.Sum(i => Math.Max(0, i.TotalAmount - i.PaidAmount - i.ReturnedAmount + i.RefundedAmount))
            };
        });

        return Ok(new { receivables, payables });
    }

    [HttpGet("aging")]
    public async Task<IActionResult> GetAging([FromQuery] string? targetType)
    {
        if (targetType is not null && targetType is not (PaymentTargetTypes.Customer or PaymentTargetTypes.Supplier))
            return BadRequest(new { message = "TargetType phải là Customer hoặc Supplier." });

        var today = DateTime.UtcNow.Date;
        var receivables = targetType == PaymentTargetTypes.Supplier ? [] : await _db.StockOuts
            .Where(x => x.Status == VoucherStatus.Confirmed && (x.TotalAmount - x.PaidAmount - x.ReturnedAmount + x.RefundedAmount) > 0)
            .Select(x => new
            {
                TargetType = PaymentTargetTypes.Customer,
                PartnerId = x.CustomerId,
                PartnerName = x.Customer.Name,
                x.Code,
                x.DueDate,
                Balance = x.TotalAmount - x.PaidAmount - x.ReturnedAmount + x.RefundedAmount
            })
            .ToListAsync();

        var payables = targetType == PaymentTargetTypes.Customer ? [] : await _db.StockIns
            .Where(x => x.Status == VoucherStatus.Confirmed && (x.TotalAmount - x.PaidAmount - x.ReturnedAmount + x.RefundedAmount) > 0)
            .Select(x => new
            {
                TargetType = PaymentTargetTypes.Supplier,
                PartnerId = x.SupplierId,
                PartnerName = x.Supplier.Name,
                x.Code,
                x.DueDate,
                Balance = x.TotalAmount - x.PaidAmount - x.ReturnedAmount + x.RefundedAmount
            })
            .ToListAsync();

        var rows = receivables.Concat(payables).Select(x =>
        {
            var overdueDays = x.DueDate.HasValue ? Math.Max(0, (today - x.DueDate.Value.Date).Days) : 0;
            var bucket = !x.DueDate.HasValue || overdueDays == 0
                ? "0-30"
                : overdueDays <= 30 ? "0-30"
                : overdueDays <= 60 ? "31-60"
                : overdueDays <= 90 ? "61-90"
                : ">90";

            return new
            {
                x.TargetType,
                x.PartnerId,
                x.PartnerName,
                InvoiceCode = x.Code,
                x.DueDate,
                x.Balance,
                OverdueDays = overdueDays,
                AgingBucket = bucket
            };
        }).ToList();

        var bucketSummary = new[] { "0-30", "31-60", "61-90", ">90" }.Select(b => new
        {
            Bucket = b,
            Count = rows.Count(r => r.AgingBucket == b),
            TotalBalance = rows.Where(r => r.AgingBucket == b).Sum(r => r.Balance)
        });

        return Ok(new { rows, bucketSummary });
    }

    [HttpGet("ledger")]
    public async Task<IActionResult> GetLedger([FromQuery] string targetType, [FromQuery] int targetId)
    {
        if (targetType == PaymentTargetTypes.Customer)
        {
            var customer = await _db.Customers.FindAsync(targetId);
            if (customer == null) return NotFound();

            var invoices = await _db.StockOuts
                .Where(s => s.CustomerId == targetId && s.Status == VoucherStatus.Confirmed)
                .OrderByDescending(s => s.ExportDate)
                .Select(s => new
                {
                    s.Id,
                    s.Code,
                    Date = s.ExportDate,
                    s.TotalAmount,
                    s.PaidAmount,
                    s.ReturnedAmount,
                    s.RefundedAmount,
                    RemainingDebt = Math.Max(0, s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount),
                    s.DueDate,
                    IsOverdue = s.DueDate.HasValue && s.DueDate.Value < DateTime.UtcNow && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0
                })
                .ToListAsync();

            var payments = await _db.Payments
                .Include(p => p.Allocations).ThenInclude(a => a.StockOut)
                .Where(p => p.CustomerId == targetId)
                .OrderByDescending(p => p.PaymentDate)
                .Select(p => new
                {
                    p.Id,
                    p.Code,
                    p.Status,
                    p.Amount,
                    p.PaymentDate,
                    p.PaymentMethod,
                    p.StockOutId,
                    p.Note,
                    Allocations = p.Allocations.Select(a => new
                    {
                        InvoiceCode = a.StockOut != null ? a.StockOut.Code : null,
                        a.Amount
                    })
                })
                .ToListAsync();

            var refunds = await _db.ReturnRefunds
                .Include(r => r.StockReturn)
                .Where(r => r.CustomerId == targetId)
                .OrderByDescending(r => r.RefundDate)
                .Select(r => new
                {
                    r.Id,
                    r.Code,
                    StockReturnCode = r.StockReturn.Code,
                    r.Amount,
                    r.RefundDate,
                    r.PaymentMethod,
                    r.Note
                })
                .ToListAsync();

            var ledgerEntries = await _db.DebtLedgerEntries
                .Include(e => e.CreatedByUser)
                .Where(e => e.TargetType == PaymentTargetTypes.Customer && e.CustomerId == targetId)
                .OrderBy(e => e.EntryDate).ThenBy(e => e.Id)
                .Select(e => new
                {
                    e.Id,
                    e.EntryType,
                    e.ReferenceCode,
                    e.DebitAmount,
                    e.CreditAmount,
                    e.BalanceAfter,
                    e.EntryDate,
                    e.Note,
                    CreatedBy = e.CreatedByUser.FullName
                })
                .ToListAsync();

            return Ok(new { partner = customer, invoices, payments, refunds, ledgerEntries });
        }
        else if (targetType == PaymentTargetTypes.Supplier)
        {
            var supplier = await _db.Suppliers.FindAsync(targetId);
            if (supplier == null) return NotFound();

            var invoices = await _db.StockIns
                .Where(s => s.SupplierId == targetId && s.Status == VoucherStatus.Confirmed)
                .OrderByDescending(s => s.ImportDate)
                .Select(s => new
                {
                    s.Id,
                    s.Code,
                    Date = s.ImportDate,
                    s.TotalAmount,
                    s.PaidAmount,
                    s.ReturnedAmount,
                    s.RefundedAmount,
                    RemainingDebt = Math.Max(0, s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount),
                    s.DueDate,
                    IsOverdue = s.DueDate.HasValue && s.DueDate.Value < DateTime.UtcNow && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0
                })
                .ToListAsync();

            var payments = await _db.Payments
                .Include(p => p.Allocations).ThenInclude(a => a.StockIn)
                .Where(p => p.SupplierId == targetId)
                .OrderByDescending(p => p.PaymentDate)
                .Select(p => new
                {
                    p.Id,
                    p.Code,
                    p.Status,
                    p.Amount,
                    p.PaymentDate,
                    p.PaymentMethod,
                    p.StockInId,
                    p.Note,
                    Allocations = p.Allocations.Select(a => new
                    {
                        InvoiceCode = a.StockIn != null ? a.StockIn.Code : null,
                        a.Amount
                    })
                })
                .ToListAsync();

            var refunds = await _db.ReturnRefunds
                .Include(r => r.StockReturn)
                .Where(r => r.SupplierId == targetId)
                .OrderByDescending(r => r.RefundDate)
                .Select(r => new
                {
                    r.Id,
                    r.Code,
                    StockReturnCode = r.StockReturn.Code,
                    r.Amount,
                    r.RefundDate,
                    r.PaymentMethod,
                    r.Note
                })
                .ToListAsync();

            var ledgerEntries = await _db.DebtLedgerEntries
                .Include(e => e.CreatedByUser)
                .Where(e => e.TargetType == PaymentTargetTypes.Supplier && e.SupplierId == targetId)
                .OrderBy(e => e.EntryDate).ThenBy(e => e.Id)
                .Select(e => new
                {
                    e.Id,
                    e.EntryType,
                    e.ReferenceCode,
                    e.DebitAmount,
                    e.CreditAmount,
                    e.BalanceAfter,
                    e.EntryDate,
                    e.Note,
                    CreatedBy = e.CreatedByUser.FullName
                })
                .ToListAsync();

            return Ok(new { partner = supplier, invoices, payments, refunds, ledgerEntries });
        }

        return BadRequest(new { message = "TargetType phải là Customer hoặc Supplier." });
    }

    [HttpGet("payments")]
    public async Task<IActionResult> GetPayments(
        [FromQuery] string? targetType = null,
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.Payments
            .Include(p => p.Customer)
            .Include(p => p.Supplier)
            .Include(p => p.User)
            .Include(p => p.ApprovedByUser)
            .Include(p => p.RejectedByUser)
            .Include(p => p.CancelledByUser)
            .Include(p => p.Allocations).ThenInclude(a => a.StockOut)
            .Include(p => p.Allocations).ThenInclude(a => a.StockIn)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(targetType))
            query = query.Where(p => p.TargetType == targetType);

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(p => p.Status == status);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p =>
                p.Code.ToLower().Contains(term) ||
                (p.Note != null && p.Note.ToLower().Contains(term)) ||
                (p.RejectionReason != null && p.RejectionReason.ToLower().Contains(term)) ||
                (p.CancellationReason != null && p.CancellationReason.ToLower().Contains(term)) ||
                (p.Customer != null && p.Customer.Name.ToLower().Contains(term)) ||
                (p.Supplier != null && p.Supplier.Name.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var list = await query
            .OrderByDescending(p => p.PaymentDate)
            .ThenByDescending(p => p.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .Select(p => new
            {
                p.Id,
                p.Code,
                p.TargetType,
                p.Status,
                PartnerName = p.TargetType == PaymentTargetTypes.Customer ? p.Customer!.Name : p.Supplier!.Name,
                p.Amount,
                p.PaymentDate,
                p.PaymentMethod,
                p.Note,
                CreatedByUserId = p.UserId,
                CreatedBy = p.User.FullName,
                ApprovedBy = p.ApprovedByUser != null ? p.ApprovedByUser.FullName : null,
                p.ApprovedAt,
                RejectedBy = p.RejectedByUser != null ? p.RejectedByUser.FullName : null,
                p.RejectedAt,
                p.RejectionReason,
                CancelledBy = p.CancelledByUser != null ? p.CancelledByUser.FullName : null,
                p.CancelledAt,
                p.CancellationReason,
                Allocations = p.Allocations.Select(a => new
                {
                    InvoiceCode = a.StockOut != null ? a.StockOut.Code : (a.StockIn != null ? a.StockIn.Code : null),
                    a.Amount
                })
            })
            .ToListAsync();

        return Ok(new PagedResult<object>(list.Cast<object>().ToList(), totalCount, pNum, pSize));
    }

    [HttpPost("payments")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
    public async Task<IActionResult> CreatePayment([FromBody] CreatePaymentRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var payDate = request.PaymentDate ?? DateTime.UtcNow;

        var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, payDate);
        if (periodErr != null) return BadRequest(new { message = periodErr });

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            if (request.TargetType == PaymentTargetTypes.Customer)
            {
                if (!request.CustomerId.HasValue)
                    return BadRequest(new { message = "Vui lòng chọn khách hàng." });

                var customer = await _db.Customers.FindAsync(request.CustomerId.Value);
                if (customer == null) return NotFound(new { message = "Khách hàng không tồn tại." });

                if (request.Amount > customer.CurrentDebt)
                    return BadRequest(new { message = $"Số tiền thu ({request.Amount:N0}) vượt quá số nợ hiện tại ({customer.CurrentDebt:N0})." });

                if (request.StockOutId.HasValue)
                {
                    var stockOut = await _db.StockOuts.FindAsync(request.StockOutId.Value);
                    if (stockOut == null || stockOut.CustomerId != customer.Id || stockOut.Status != VoucherStatus.Confirmed)
                        return BadRequest(new { message = "Phiếu xuất không hợp lệ." });

                    var remaining = stockOut.TotalAmount - stockOut.PaidAmount - stockOut.ReturnedAmount + stockOut.RefundedAmount;
                    if (request.Amount > remaining)
                        return BadRequest(new { message = $"Số tiền thanh toán vượt quá phần nợ còn lại của phiếu {stockOut.Code} ({remaining:N0})." });
                }

                var payment = new Payment
                {
                    Code = $"PT-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
                    TargetType = PaymentTargetTypes.Customer,
                    Status = PaymentStatus.Pending,
                    CustomerId = customer.Id,
                    StockOutId = request.StockOutId,
                    Amount = request.Amount,
                    PaymentDate = payDate,
                    PaymentMethod = request.PaymentMethod,
                    Note = request.Note?.Trim(),
                    UserId = userId
                };

                _db.Payments.Add(payment);
                await _db.SaveChangesAsync();

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "CREATE_PAYMENT",
                    EntityType = "Payment",
                    EntityId = payment.Code,
                    Details = $"Lập phiếu thu chờ duyệt {payment.Code} ({request.Amount:N0}) cho KH {customer.Name}. Ghi chú: {payment.Note ?? "-"}",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });
                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                return Ok(new
                {
                    payment.Id,
                    payment.Code,
                    payment.Status,
                    payment.TargetType,
                    payment.CustomerId,
                    payment.StockOutId,
                    payment.Amount,
                    payment.PaymentDate,
                    payment.PaymentMethod,
                    payment.Note
                });
            }
            else if (request.TargetType == PaymentTargetTypes.Supplier)
            {
                if (!request.SupplierId.HasValue)
                    return BadRequest(new { message = "Vui lòng chọn nhà cung cấp." });

                var supplier = await _db.Suppliers.FindAsync(request.SupplierId.Value);
                if (supplier == null) return NotFound(new { message = "Nhà cung cấp không tồn tại." });

                if (request.Amount > supplier.CurrentDebt)
                    return BadRequest(new { message = $"Số tiền trả ({request.Amount:N0}) vượt quá số nợ hiện tại ({supplier.CurrentDebt:N0})." });

                if (request.StockInId.HasValue)
                {
                    var stockIn = await _db.StockIns.FindAsync(request.StockInId.Value);
                    if (stockIn == null || stockIn.SupplierId != supplier.Id || stockIn.Status != VoucherStatus.Confirmed)
                        return BadRequest(new { message = "Phiếu nhập không hợp lệ." });

                    var remaining = stockIn.TotalAmount - stockIn.PaidAmount - stockIn.ReturnedAmount + stockIn.RefundedAmount;
                    if (request.Amount > remaining)
                        return BadRequest(new { message = $"Số tiền thanh toán vượt quá phần nợ còn lại của phiếu {stockIn.Code} ({remaining:N0})." });
                }

                var payment = new Payment
                {
                    Code = $"PC-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
                    TargetType = PaymentTargetTypes.Supplier,
                    Status = PaymentStatus.Pending,
                    SupplierId = supplier.Id,
                    StockInId = request.StockInId,
                    Amount = request.Amount,
                    PaymentDate = payDate,
                    PaymentMethod = request.PaymentMethod,
                    Note = request.Note?.Trim(),
                    UserId = userId
                };

                _db.Payments.Add(payment);
                await _db.SaveChangesAsync();

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "CREATE_PAYMENT",
                    EntityType = "Payment",
                    EntityId = payment.Code,
                    Details = $"Lập phiếu chi chờ duyệt {payment.Code} ({request.Amount:N0}) cho NCC {supplier.Name}. Ghi chú: {payment.Note ?? "-"}",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });
                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                return Ok(new
                {
                    payment.Id,
                    payment.Code,
                    payment.Status,
                    payment.TargetType,
                    payment.SupplierId,
                    payment.StockInId,
                    payment.Amount,
                    payment.PaymentDate,
                    payment.PaymentMethod,
                    payment.Note
                });
            }

            return BadRequest(new { message = "TargetType không hợp lệ." });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Công nợ hoặc chứng từ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi lập phiếu thanh toán công nợ ({TargetType}, CustomerId={CustomerId}, SupplierId={SupplierId})",
                request.TargetType, request.CustomerId, request.SupplierId);
            return StatusCode(500, new { message = "Lỗi khi lập phiếu thanh toán. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("payments/{id:int}/approve")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> ApprovePayment(int id)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var payment = await _db.Payments
                .Include(p => p.Customer)
                .Include(p => p.Supplier)
                .FirstOrDefaultAsync(p => p.Id == id);
            if (payment == null) return NotFound(new { message = "Phiếu thu/chi không tồn tại." });
            if (payment.Status != PaymentStatus.Pending)
                return BadRequest(new { message = "Phiếu thu/chi không ở trạng thái chờ duyệt." });
            if (payment.UserId == userId)
                return StatusCode(403, new { message = "Quản trị viên khác người lập mới được duyệt phiếu thu/chi." });

            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, payment.PaymentDate);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            var now = DateTime.UtcNow;
            var nowPeriodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, now);
            if (nowPeriodErr != null) return BadRequest(new { message = nowPeriodErr });

            if (payment.TargetType == PaymentTargetTypes.Customer)
            {
                var customer = payment.Customer ?? await _db.Customers.FindAsync(payment.CustomerId);
                if (customer == null) return NotFound(new { message = "Khách hàng không tồn tại." });
                if (payment.Amount > customer.CurrentDebt)
                    return BadRequest(new { message = $"Số tiền thu ({payment.Amount:N0}) vượt quá số nợ hiện tại ({customer.CurrentDebt:N0})." });

                var appliedAllocations = new List<(int InvoiceId, decimal Amount)>();
                if (payment.StockOutId.HasValue)
                {
                    var stockOut = await _db.StockOuts.FindAsync(payment.StockOutId.Value);
                    if (stockOut == null || stockOut.CustomerId != customer.Id || stockOut.Status != VoucherStatus.Confirmed)
                        return BadRequest(new { message = "Phiếu xuất không hợp lệ." });

                    var remaining = stockOut.TotalAmount - stockOut.PaidAmount - stockOut.ReturnedAmount + stockOut.RefundedAmount;
                    if (payment.Amount > remaining)
                        return BadRequest(new { message = $"Số tiền thanh toán vượt quá phần nợ còn lại của phiếu {stockOut.Code} ({remaining:N0})." });

                    stockOut.PaidAmount += payment.Amount;
                    appliedAllocations.Add((stockOut.Id, payment.Amount));
                }
                else
                {
                    var openInvoices = await _db.StockOuts
                        .Where(s => s.CustomerId == customer.Id && s.Status == VoucherStatus.Confirmed && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0)
                        .OrderBy(s => s.DueDate ?? s.ExportDate)
                        .ThenBy(s => s.Id)
                        .ToListAsync();

                    var remainingPayment = payment.Amount;
                    foreach (var invoice in openInvoices)
                    {
                        var invRemain = invoice.TotalAmount - invoice.PaidAmount - invoice.ReturnedAmount + invoice.RefundedAmount;
                        var allocation = Math.Min(remainingPayment, invRemain);
                        if (allocation <= 0) continue;
                        invoice.PaidAmount += allocation;
                        appliedAllocations.Add((invoice.Id, allocation));
                        remainingPayment -= allocation;
                        if (remainingPayment == 0) break;
                    }
                }

                foreach (var allocation in appliedAllocations)
                    payment.Allocations.Add(new PaymentAllocation { StockOutId = allocation.InvoiceId, Amount = allocation.Amount });

                payment.Status = PaymentStatus.Approved;
                payment.ApprovedByUserId = userId;
                payment.ApprovedAt = now;

                DebtLedgerService.AppendCustomerEntry(
                    _db, customer, DebtLedgerEntryTypes.PaymentReceipt, payment.Code,
                    debitAmount: 0, creditAmount: payment.Amount, entryDate: payment.PaymentDate, userId: userId,
                    note: string.IsNullOrWhiteSpace(payment.Note) ? $"Thu tiền KH ({payment.PaymentMethod})" : payment.Note,
                    stockOutId: payment.StockOutId, paymentId: payment.Id);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "APPROVE_PAYMENT",
                    EntityType = "Payment",
                    EntityId = payment.Code,
                    Details = $"Duyệt phiếu thu {payment.Code} ({payment.Amount:N0}) cho KH {customer.Name}",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });

                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                return Ok(new
                {
                    payment.Id,
                    payment.Code,
                    payment.Status,
                    payment.TargetType,
                    payment.CustomerId,
                    payment.StockOutId,
                    payment.Amount,
                    payment.PaymentDate,
                    payment.PaymentMethod,
                    payment.Note,
                    payment.ApprovedAt,
                    Allocations = appliedAllocations.Select(a => new { StockOutId = a.InvoiceId, a.Amount }).ToList()
                });
            }
            else if (payment.TargetType == PaymentTargetTypes.Supplier)
            {
                var supplier = payment.Supplier ?? await _db.Suppliers.FindAsync(payment.SupplierId);
                if (supplier == null) return NotFound(new { message = "Nhà cung cấp không tồn tại." });
                if (payment.Amount > supplier.CurrentDebt)
                    return BadRequest(new { message = $"Số tiền trả ({payment.Amount:N0}) vượt quá số nợ hiện tại ({supplier.CurrentDebt:N0})." });

                var appliedAllocations = new List<(int InvoiceId, decimal Amount)>();
                if (payment.StockInId.HasValue)
                {
                    var stockIn = await _db.StockIns.FindAsync(payment.StockInId.Value);
                    if (stockIn == null || stockIn.SupplierId != supplier.Id || stockIn.Status != VoucherStatus.Confirmed)
                        return BadRequest(new { message = "Phiếu nhập không hợp lệ." });

                    var remaining = stockIn.TotalAmount - stockIn.PaidAmount - stockIn.ReturnedAmount + stockIn.RefundedAmount;
                    if (payment.Amount > remaining)
                        return BadRequest(new { message = $"Số tiền thanh toán vượt quá phần nợ còn lại của phiếu {stockIn.Code} ({remaining:N0})." });

                    stockIn.PaidAmount += payment.Amount;
                    appliedAllocations.Add((stockIn.Id, payment.Amount));
                }
                else
                {
                    var openInvoices = await _db.StockIns
                        .Where(s => s.SupplierId == supplier.Id && s.Status == VoucherStatus.Confirmed && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0)
                        .OrderBy(s => s.DueDate ?? s.ImportDate)
                        .ThenBy(s => s.Id)
                        .ToListAsync();

                    var remainingPayment = payment.Amount;
                    foreach (var invoice in openInvoices)
                    {
                        var invRemain = invoice.TotalAmount - invoice.PaidAmount - invoice.ReturnedAmount + invoice.RefundedAmount;
                        var allocation = Math.Min(remainingPayment, invRemain);
                        if (allocation <= 0) continue;
                        invoice.PaidAmount += allocation;
                        appliedAllocations.Add((invoice.Id, allocation));
                        remainingPayment -= allocation;
                        if (remainingPayment == 0) break;
                    }
                }

                foreach (var allocation in appliedAllocations)
                    payment.Allocations.Add(new PaymentAllocation { StockInId = allocation.InvoiceId, Amount = allocation.Amount });

                payment.Status = PaymentStatus.Approved;
                payment.ApprovedByUserId = userId;
                payment.ApprovedAt = now;

                DebtLedgerService.AppendSupplierEntry(
                    _db, supplier, DebtLedgerEntryTypes.PaymentDisbursement, payment.Code,
                    debitAmount: 0, creditAmount: payment.Amount, entryDate: payment.PaymentDate, userId: userId,
                    note: string.IsNullOrWhiteSpace(payment.Note) ? $"Chi trả NCC ({payment.PaymentMethod})" : payment.Note,
                    stockInId: payment.StockInId, paymentId: payment.Id);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "APPROVE_PAYMENT",
                    EntityType = "Payment",
                    EntityId = payment.Code,
                    Details = $"Duyệt phiếu chi {payment.Code} ({payment.Amount:N0}) cho NCC {supplier.Name}",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });

                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                return Ok(new
                {
                    payment.Id,
                    payment.Code,
                    payment.Status,
                    payment.TargetType,
                    payment.SupplierId,
                    payment.StockInId,
                    payment.Amount,
                    payment.PaymentDate,
                    payment.PaymentMethod,
                    payment.Note,
                    payment.ApprovedAt,
                    Allocations = appliedAllocations.Select(a => new { StockInId = a.InvoiceId, a.Amount }).ToList()
                });
            }

            return BadRequest(new { message = "TargetType không hợp lệ." });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu thu/chi hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi duyệt phiếu thanh toán (PaymentId={PaymentId})", id);
            return StatusCode(500, new { message = "Lỗi khi duyệt phiếu thanh toán. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("payments/{id:int}/reject")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> RejectPayment(int id, [FromBody] ActionReasonRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "Vui lòng nhập lý do từ chối phiếu thu/chi." });

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var reason = request.Reason.Trim();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var payment = await _db.Payments.FirstOrDefaultAsync(p => p.Id == id);
            if (payment == null) return NotFound(new { message = "Phiếu thu/chi không tồn tại." });
            if (payment.Status != PaymentStatus.Pending)
                return BadRequest(new { message = "Phiếu thu/chi không ở trạng thái chờ duyệt." });
            if (payment.UserId == userId)
                return StatusCode(403, new { message = "Quản trị viên khác người lập mới được từ chối phiếu thu/chi." });

            payment.Status = PaymentStatus.Rejected;
            payment.RejectedByUserId = userId;
            payment.RejectedAt = DateTime.UtcNow;
            payment.RejectionReason = reason;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "REJECT_PAYMENT",
                EntityType = "Payment",
                EntityId = payment.Code,
                Details = $"Từ chối phiếu {payment.Code}. Lý do: {reason}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { message = $"Đã từ chối phiếu {payment.Code}.", payment.Id, payment.Code, payment.Status, payment.RejectionReason });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu thu/chi đã được xử lý bởi giao dịch khác. Vui lòng tải lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi từ chối phiếu thanh toán (PaymentId={PaymentId})", id);
            return StatusCode(500, new { message = "Lỗi khi từ chối phiếu thanh toán. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("payments/{id:int}/cancel")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> CancelPayment(int id, [FromBody] ActionReasonRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "Vui lòng nhập lý do hủy phiếu thu/chi." });

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var reason = request.Reason.Trim();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var payment = await _db.Payments
                .Include(p => p.Customer)
                .Include(p => p.Supplier)
                .Include(p => p.Allocations).ThenInclude(a => a.StockOut)
                .Include(p => p.Allocations).ThenInclude(a => a.StockIn)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (payment == null) return NotFound(new { message = "Phiếu thu/chi không tồn tại." });
            if (payment.Status != PaymentStatus.Approved)
                return BadRequest(new { message = "Chỉ được hủy phiếu thu/chi đã duyệt." });

            var now = DateTime.UtcNow;
            var origPeriodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, payment.PaymentDate);
            if (origPeriodErr != null) return BadRequest(new { message = origPeriodErr });
            var nowPeriodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, now);
            if (nowPeriodErr != null) return BadRequest(new { message = nowPeriodErr });

            var refCreatedAt = payment.ApprovedAt ?? payment.CreatedAt;
            var refDate = payment.PaymentDate;

            if (payment.TargetType == PaymentTargetTypes.Customer)
            {
                var customer = payment.Customer ?? await _db.Customers.FindAsync(payment.CustomerId);
                if (customer == null) return NotFound(new { message = "Khách hàng không tồn tại." });

                var stockOutIds = payment.Allocations
                    .Where(a => a.StockOutId.HasValue)
                    .Select(a => a.StockOutId!.Value)
                    .ToHashSet();
                if (payment.StockOutId.HasValue) stockOutIds.Add(payment.StockOutId.Value);

                if (stockOutIds.Count > 0)
                {
                    var hasLaterReturn = await _db.StockReturns.AnyAsync(r =>
                        r.StockOutId.HasValue &&
                        stockOutIds.Contains(r.StockOutId.Value) &&
                        (r.CreatedAt >= refCreatedAt || r.ReturnDate >= refDate));
                    if (hasLaterReturn)
                        return BadRequest(new { message = "Không thể hủy phiếu thu vì hóa đơn liên quan đã phát sinh trả hàng sau thanh toán này." });

                    var hasLaterRefund = await _db.ReturnRefunds.AnyAsync(rf =>
                        rf.StockReturn.StockOutId.HasValue &&
                        stockOutIds.Contains(rf.StockReturn.StockOutId.Value) &&
                        (rf.CreatedAt >= refCreatedAt || rf.RefundDate >= refDate));
                    if (hasLaterRefund)
                        return BadRequest(new { message = "Không thể hủy phiếu thu vì hóa đơn liên quan đã phát sinh hoàn tiền sau thanh toán này." });
                }

                foreach (var alloc in payment.Allocations)
                {
                    if (alloc.StockOut == null) continue;
                    var newPaid = alloc.StockOut.PaidAmount - alloc.Amount;
                    if (newPaid < 0 || newPaid < alloc.StockOut.RefundedAmount)
                        return BadRequest(new { message = $"Không thể hủy phiếu thu vì hóa đơn {alloc.StockOut.Code} đã có hoàn tiền vượt phần thanh toán còn lại." });
                    alloc.StockOut.PaidAmount = newPaid;
                }

                payment.Status = PaymentStatus.Cancelled;
                payment.CancelledByUserId = userId;
                payment.CancelledAt = now;
                payment.CancellationReason = reason;

                DebtLedgerService.AppendCustomerEntry(
                    _db, customer, DebtLedgerEntryTypes.PaymentReceiptReversal, payment.Code,
                    debitAmount: payment.Amount, creditAmount: 0, entryDate: now, userId: userId,
                    note: $"Bút toán đảo hủy phiếu thu {payment.Code}. Lý do: {reason}",
                    stockOutId: payment.StockOutId, paymentId: payment.Id);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "CANCEL_PAYMENT",
                    EntityType = "Payment",
                    EntityId = payment.Code,
                    Details = $"Hủy phiếu thu {payment.Code} ({payment.Amount:N0}). Lý do: {reason}",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return Ok(new { message = $"Đã hủy phiếu thu {payment.Code} bằng bút toán đảo.", payment.Id, payment.Code, payment.Status, payment.CancellationReason });
            }
            else if (payment.TargetType == PaymentTargetTypes.Supplier)
            {
                var supplier = payment.Supplier ?? await _db.Suppliers.FindAsync(payment.SupplierId);
                if (supplier == null) return NotFound(new { message = "Nhà cung cấp không tồn tại." });

                var stockInIds = payment.Allocations
                    .Where(a => a.StockInId.HasValue)
                    .Select(a => a.StockInId!.Value)
                    .ToHashSet();
                if (payment.StockInId.HasValue) stockInIds.Add(payment.StockInId.Value);

                if (stockInIds.Count > 0)
                {
                    var hasLaterReturn = await _db.StockReturns.AnyAsync(r =>
                        r.StockInId.HasValue &&
                        stockInIds.Contains(r.StockInId.Value) &&
                        (r.CreatedAt >= refCreatedAt || r.ReturnDate >= refDate));
                    if (hasLaterReturn)
                        return BadRequest(new { message = "Không thể hủy phiếu chi vì hóa đơn liên quan đã phát sinh trả hàng sau thanh toán này." });

                    var hasLaterRefund = await _db.ReturnRefunds.AnyAsync(rf =>
                        rf.StockReturn.StockInId.HasValue &&
                        stockInIds.Contains(rf.StockReturn.StockInId.Value) &&
                        (rf.CreatedAt >= refCreatedAt || rf.RefundDate >= refDate));
                    if (hasLaterRefund)
                        return BadRequest(new { message = "Không thể hủy phiếu chi vì hóa đơn liên quan đã phát sinh hoàn tiền sau thanh toán này." });
                }

                foreach (var alloc in payment.Allocations)
                {
                    if (alloc.StockIn == null) continue;
                    var newPaid = alloc.StockIn.PaidAmount - alloc.Amount;
                    if (newPaid < 0 || newPaid < alloc.StockIn.RefundedAmount)
                        return BadRequest(new { message = $"Không thể hủy phiếu chi vì hóa đơn {alloc.StockIn.Code} đã có hoàn tiền vượt phần thanh toán còn lại." });
                    alloc.StockIn.PaidAmount = newPaid;
                }

                payment.Status = PaymentStatus.Cancelled;
                payment.CancelledByUserId = userId;
                payment.CancelledAt = now;
                payment.CancellationReason = reason;

                DebtLedgerService.AppendSupplierEntry(
                    _db, supplier, DebtLedgerEntryTypes.PaymentDisbursementReversal, payment.Code,
                    debitAmount: payment.Amount, creditAmount: 0, entryDate: now, userId: userId,
                    note: $"Bút toán đảo hủy phiếu chi {payment.Code}. Lý do: {reason}",
                    stockInId: payment.StockInId, paymentId: payment.Id);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "CANCEL_PAYMENT",
                    EntityType = "Payment",
                    EntityId = payment.Code,
                    Details = $"Hủy phiếu chi {payment.Code} ({payment.Amount:N0}). Lý do: {reason}",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return Ok(new { message = $"Đã hủy phiếu chi {payment.Code} bằng bút toán đảo.", payment.Id, payment.Code, payment.Status, payment.CancellationReason });
            }

            return BadRequest(new { message = "TargetType không hợp lệ." });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu thu/chi hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi hủy phiếu thanh toán (PaymentId={PaymentId})", id);
            return StatusCode(500, new { message = "Lỗi khi hủy phiếu thanh toán. Vui lòng thử lại sau." });
        }
    }

    [HttpGet("payments/{id:int}/pdf")]
    public async Task<IActionResult> ExportPaymentPdf(int id)
    {
        var payment = await _db.Payments
            .Include(p => p.Customer)
            .Include(p => p.Supplier)
            .Include(p => p.User)
            .Include(p => p.ApprovedByUser)
            .Include(p => p.RejectedByUser)
            .Include(p => p.CancelledByUser)
            .Include(p => p.Allocations).ThenInclude(a => a.StockOut)
            .Include(p => p.Allocations).ThenInclude(a => a.StockIn)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (payment == null) return NotFound();

        var isReceipt = payment.TargetType == PaymentTargetTypes.Customer;
        var title = isReceipt ? "PHIẾU THU TIỀN" : "PHIẾU CHI TIỀN";
        var partnerLabel = isReceipt ? "Khách hàng" : "Nhà cung cấp";
        var partnerName = isReceipt ? (payment.Customer?.Name ?? "-") : (payment.Supplier?.Name ?? "-");
        var partnerCode = isReceipt ? (payment.Customer?.Code ?? "-") : (payment.Supplier?.Code ?? "-");
        var partnerPhone = isReceipt ? (payment.Customer?.Phone ?? "-") : (payment.Supplier?.Phone ?? "-");
        var statusLabel = payment.Status switch
        {
            PaymentStatus.Pending => "Chờ duyệt",
            PaymentStatus.Approved => "Đã duyệt",
            PaymentStatus.Rejected => "Đã từ chối",
            PaymentStatus.Cancelled => "ĐÃ HỦY",
            _ => payment.Status
        };
        var methodLabel = payment.PaymentMethod == "BankTransfer" ? "Chuyển khoản" : "Tiền mặt";
        var paymentBizDate = DebtLedgerService.ToBusinessTime(payment.PaymentDate);

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text(title).Bold().FontSize(16).AlignCenter();
                    col.Item().Text($"Mã phiếu: {payment.Code}  |  Trạng thái: {statusLabel}").AlignCenter();
                    col.Item().PaddingTop(8).Text($"Ngày chứng từ: {paymentBizDate:dd/MM/yyyy HH:mm}  |  Phương thức: {methodLabel}");
                    col.Item().Text($"{partnerLabel}: {partnerCode} - {partnerName}  |  SĐT: {partnerPhone}");
                    col.Item().Text($"Người lập: {payment.User.FullName}" + (payment.ApprovedByUser != null ? $"  |  Người duyệt: {payment.ApprovedByUser.FullName}" : ""));
                });

                page.Content().PaddingTop(14).Column(col =>
                {
                    col.Item().Border(1).BorderColor(Colors.Grey.Lighten1).Padding(10).Column(box =>
                    {
                        box.Item().Text($"Số tiền: {payment.Amount:N0} VNĐ").Bold().FontSize(13);
                        box.Item().PaddingTop(4).Text($"Diễn giải / Ghi chú: {(string.IsNullOrWhiteSpace(payment.Note) ? "-" : payment.Note)}");
                        if (!string.IsNullOrWhiteSpace(payment.RejectionReason))
                            box.Item().PaddingTop(4).Text($"Lý do từ chối: {payment.RejectionReason} ({payment.RejectedByUser?.FullName})");
                        if (!string.IsNullOrWhiteSpace(payment.CancellationReason))
                            box.Item().PaddingTop(4).Text($"Lý do hủy: {payment.CancellationReason} ({payment.CancelledByUser?.FullName})");
                    });

                    if (payment.Allocations.Any())
                    {
                        col.Item().PaddingTop(12).Text("Chi tiết phân bổ hóa đơn:").Bold();
                        col.Item().PaddingTop(4).Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(1);
                                cols.RelativeColumn(3);
                                cols.RelativeColumn(2);
                            });
                            table.Header(h =>
                            {
                                h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("STT").Bold();
                                h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Mã hóa đơn").Bold();
                                h.Cell().Background(Colors.Grey.Lighten3).Padding(4).AlignRight().Text("Số tiền phân bổ (VNĐ)").Bold();
                            });
                            int idx = 1;
                            foreach (var a in payment.Allocations)
                            {
                                var invCode = a.StockOut?.Code ?? a.StockIn?.Code ?? "-";
                                table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text((idx++).ToString());
                                table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(invCode);
                                table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(a.Amount.ToString("N0"));
                            }
                        });
                    }

                    col.Item().PaddingTop(36).Row(row =>
                    {
                        row.RelativeItem().AlignCenter().Text("Người lập phiếu\n(Ký, họ tên)");
                        row.RelativeItem().AlignCenter().Text(isReceipt ? "Người nộp tiền\n(Ký, họ tên)" : "Người nhận tiền\n(Ký, họ tên)");
                        row.RelativeItem().AlignCenter().Text("Kế toán trưởng\n(Ký, họ tên)");
                        row.RelativeItem().AlignCenter().Text("Người duyệt\n(Ký, họ tên)");
                    });
                });

                page.Footer().AlignRight().Text($"Ngày in: {DebtLedgerService.ToBusinessTime(DateTime.UtcNow):dd/MM/yyyy HH:mm}");
            });
        }).GeneratePdf();

        return File(pdfBytes, "application/pdf", $"{payment.Code}.pdf");
    }

    [HttpGet("periods")]
    public async Task<IActionResult> GetPeriods()
    {
        var list = await _db.AccountingPeriods
            .Include(p => p.LockedByUser)
            .OrderByDescending(p => p.PeriodKey)
            .Select(p => new
            {
                p.Id,
                p.Year,
                p.Month,
                p.PeriodKey,
                p.IsLocked,
                p.LockedAt,
                LockedBy = p.LockedByUser != null ? p.LockedByUser.FullName : null,
                p.Note
            })
            .ToListAsync();
        return Ok(list);
    }

    [HttpPost("periods/lock")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
    public async Task<IActionResult> LockPeriod([FromBody] LockPeriodRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var key = $"{request.Year:D4}-{request.Month:D2}";
        var period = await _db.AccountingPeriods.FirstOrDefaultAsync(p => p.PeriodKey == key);
        if (period == null)
        {
            period = new AccountingPeriod { Year = request.Year, Month = request.Month, PeriodKey = key };
            _db.AccountingPeriods.Add(period);
        }

        period.IsLocked = true;
        period.LockedAt = DateTime.UtcNow;
        period.LockedByUserId = userId;
        period.Note = request.Note?.Trim();

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "LockPeriod",
            EntityType = "AccountingPeriod",
            EntityId = key,
            Details = $"Khóa kỳ kế toán {key}",
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
        });
        await _db.SaveChangesAsync();
        return Ok(new { message = $"Đã khóa kỳ kế toán {request.Month:D2}/{request.Year}." });
    }

    [HttpPost("periods/unlock")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> UnlockPeriod([FromBody] LockPeriodRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var key = $"{request.Year:D4}-{request.Month:D2}";
        var period = await _db.AccountingPeriods.FirstOrDefaultAsync(p => p.PeriodKey == key);
        if (period == null || !period.IsLocked)
            return BadRequest(new { message = $"Kỳ kế toán {request.Month:D2}/{request.Year} hiện không bị khóa." });

        period.IsLocked = false;
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "UnlockPeriod",
            EntityType = "AccountingPeriod",
            EntityId = key,
            Details = $"Mở khóa kỳ kế toán {key}",
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
        });
        await _db.SaveChangesAsync();
        return Ok(new { message = $"Đã mở khóa kỳ kế toán {request.Month:D2}/{request.Year}." });
    }
}
