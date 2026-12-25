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
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.Payments
            .Include(p => p.Customer)
            .Include(p => p.Supplier)
            .Include(p => p.User)
            .Include(p => p.Allocations).ThenInclude(a => a.StockOut)
            .Include(p => p.Allocations).ThenInclude(a => a.StockIn)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(targetType))
            query = query.Where(p => p.TargetType == targetType);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p =>
                p.Code.ToLower().Contains(term) ||
                (p.Note != null && p.Note.ToLower().Contains(term)) ||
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
                PartnerName = p.TargetType == PaymentTargetTypes.Customer ? p.Customer!.Name : p.Supplier!.Name,
                p.Amount,
                p.PaymentDate,
                p.PaymentMethod,
                p.Note,
                CreatedBy = p.User.FullName,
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

                var openInvoices = await _db.StockOuts
                    .Where(s => s.CustomerId == customer.Id && s.Status == VoucherStatus.Confirmed && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0)
                    .OrderBy(s => s.DueDate ?? s.ExportDate)
                    .ThenBy(s => s.Id)
                    .ToListAsync();
                var appliedAllocations = new List<(int InvoiceId, decimal Amount)>();

                if (request.StockOutId.HasValue)
                {
                    var stockOut = await _db.StockOuts.FindAsync(request.StockOutId.Value);
                    if (stockOut == null || stockOut.CustomerId != customer.Id || stockOut.Status != VoucherStatus.Confirmed)
                        return BadRequest(new { message = "Phiếu xuất không hợp lệ." });

                    var remaining = stockOut.TotalAmount - stockOut.PaidAmount - stockOut.ReturnedAmount + stockOut.RefundedAmount;
                    if (request.Amount > remaining)
                        return BadRequest(new { message = $"Số tiền thanh toán vượt quá phần nợ còn lại của phiếu {stockOut.Code} ({remaining:N0})." });

                    stockOut.PaidAmount += request.Amount;
                    appliedAllocations.Add((stockOut.Id, request.Amount));
                }
                else
                {
                    var remainingPayment = request.Amount;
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

                var payment = new Payment
                {
                    Code = $"PT-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
                    TargetType = PaymentTargetTypes.Customer,
                    CustomerId = customer.Id,
                    StockOutId = request.StockOutId,
                    Amount = request.Amount,
                    PaymentDate = payDate,
                    PaymentMethod = request.PaymentMethod,
                    Note = request.Note?.Trim(),
                    UserId = userId
                };
                foreach (var allocation in appliedAllocations)
                    payment.Allocations.Add(new PaymentAllocation { StockOutId = allocation.InvoiceId, Amount = allocation.Amount });

                _db.Payments.Add(payment);
                await _db.SaveChangesAsync();

                DebtLedgerService.AppendCustomerEntry(
                    _db, customer, DebtLedgerEntryTypes.PaymentReceipt, payment.Code,
                    debitAmount: 0, creditAmount: request.Amount, entryDate: payDate, userId: userId,
                    note: string.IsNullOrWhiteSpace(request.Note) ? $"Thu tiền KH ({payment.PaymentMethod})" : request.Note.Trim(),
                    stockOutId: request.StockOutId, paymentId: payment.Id);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "Create",
                    EntityType = "Payment",
                    EntityId = payment.Code,
                    Details = $"Customer payment {request.Amount:N0}",
                    IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
                });
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return Ok(new
                {
                    payment.Id,
                    payment.Code,
                    payment.TargetType,
                    payment.CustomerId,
                    payment.StockOutId,
                    payment.Amount,
                    payment.PaymentDate,
                    payment.PaymentMethod,
                    payment.Note,
                    Allocations = appliedAllocations.Select(a => new { StockOutId = a.InvoiceId, a.Amount }).ToList()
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

                var openInvoices = await _db.StockIns
                    .Where(s => s.SupplierId == supplier.Id && s.Status == VoucherStatus.Confirmed && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0)
                    .OrderBy(s => s.DueDate ?? s.ImportDate)
                    .ThenBy(s => s.Id)
                    .ToListAsync();
                var appliedAllocations = new List<(int InvoiceId, decimal Amount)>();

                if (request.StockInId.HasValue)
                {
                    var stockIn = await _db.StockIns.FindAsync(request.StockInId.Value);
                    if (stockIn == null || stockIn.SupplierId != supplier.Id || stockIn.Status != VoucherStatus.Confirmed)
                        return BadRequest(new { message = "Phiếu nhập không hợp lệ." });

                    var remaining = stockIn.TotalAmount - stockIn.PaidAmount - stockIn.ReturnedAmount + stockIn.RefundedAmount;
                    if (request.Amount > remaining)
                        return BadRequest(new { message = $"Số tiền thanh toán vượt quá phần nợ còn lại của phiếu {stockIn.Code} ({remaining:N0})." });

                    stockIn.PaidAmount += request.Amount;
                    appliedAllocations.Add((stockIn.Id, request.Amount));
                }
                else
                {
                    var remainingPayment = request.Amount;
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

                var payment = new Payment
                {
                    Code = $"PC-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
                    TargetType = PaymentTargetTypes.Supplier,
                    SupplierId = supplier.Id,
                    StockInId = request.StockInId,
                    Amount = request.Amount,
                    PaymentDate = payDate,
                    PaymentMethod = request.PaymentMethod,
                    Note = request.Note?.Trim(),
                    UserId = userId
                };
                foreach (var allocation in appliedAllocations)
                    payment.Allocations.Add(new PaymentAllocation { StockInId = allocation.InvoiceId, Amount = allocation.Amount });

                _db.Payments.Add(payment);
                await _db.SaveChangesAsync();

                DebtLedgerService.AppendSupplierEntry(
                    _db, supplier, DebtLedgerEntryTypes.PaymentDisbursement, payment.Code,
                    debitAmount: 0, creditAmount: request.Amount, entryDate: payDate, userId: userId,
                    note: string.IsNullOrWhiteSpace(request.Note) ? $"Chi trả NCC ({payment.PaymentMethod})" : request.Note.Trim(),
                    stockInId: request.StockInId, paymentId: payment.Id);

                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = userId,
                    Action = "Create",
                    EntityType = "Payment",
                    EntityId = payment.Code,
                    Details = $"Supplier payment {request.Amount:N0}",
                    IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
                });
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return Ok(new
                {
                    payment.Id,
                    payment.Code,
                    payment.TargetType,
                    payment.SupplierId,
                    payment.StockInId,
                    payment.Amount,
                    payment.PaymentDate,
                    payment.PaymentMethod,
                    payment.Note,
                    Allocations = appliedAllocations.Select(a => new { StockInId = a.InvoiceId, a.Amount }).ToList()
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
            _logger.LogError(ex, "Lỗi khi ghi nhận thanh toán công nợ ({TargetType}, CustomerId={CustomerId}, SupplierId={SupplierId})",
                request.TargetType, request.CustomerId, request.SupplierId);
            return StatusCode(500, new { message = "Lỗi khi ghi nhận thanh toán. Vui lòng thử lại sau." });
        }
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
