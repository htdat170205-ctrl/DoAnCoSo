using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Api.Controllers;

public record ApplyCreditLimitRequest(
    [Required] string PartnerType, // "Customer" | "Supplier"
    int PartnerId,
    [Range(0, double.MaxValue)] decimal NewDebtLimit,
    string? Note
);

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CreditScoringController : ControllerBase
{
    private readonly AppDbContext _db;
    public CreditScoringController(AppDbContext db) => _db = db;

    [HttpGet("customers")]
    public async Task<ActionResult<IEnumerable<CreditScoreResult>>> GetCustomerScores()
    {
        var now = DateTime.UtcNow;
        var customers = await _db.Customers.OrderBy(c => c.Id).ToListAsync();
        var stockOuts = await _db.StockOuts
            .Where(s => s.Status == VoucherStatus.Confirmed)
            .ToListAsync();
        var returns = await _db.StockReturns
            .Where(r => r.ReturnType == ReturnTypes.SalesReturn && r.CustomerId.HasValue)
            .ToListAsync();

        var results = customers.Select(c =>
        {
            var invs = stockOuts.Where(s => s.CustomerId == c.Id).ToList();
            var rets = returns.Where(r => r.CustomerId == c.Id).ToList();

            int onTime = invs.Count(s =>
            {
                var remaining = Math.Max(0, s.TotalAmount - s.PaidAmount - s.ReturnedAmount);
                return remaining == 0 || !s.DueDate.HasValue || s.DueDate.Value >= now;
            });

            var overdueList = invs.Where(s =>
            {
                var remaining = Math.Max(0, s.TotalAmount - s.PaidAmount - s.ReturnedAmount);
                return remaining > 0 && s.DueDate.HasValue && s.DueDate.Value < now;
            }).ToList();

            double avgOverdueDays = overdueList.Count > 0
                ? overdueList.Average(s => (now - s.DueDate!.Value).TotalDays)
                : 0.0;

            var input = new CreditFeatureInput(
                PartnerId: c.Id,
                PartnerType: PaymentTargetTypes.Customer,
                Code: c.Code,
                Name: c.Name,
                CurrentDebt: c.CurrentDebt,
                CurrentDebtLimit: c.DebtLimit,
                TotalInvoices: invs.Count,
                OnTimeInvoices: onTime,
                OverdueInvoices: overdueList.Count,
                AvgOverdueDays: avgOverdueDays,
                TotalVolume: invs.Sum(s => s.TotalAmount),
                TotalReturnAmount: rets.Sum(r => r.TotalAmount),
                OrderAmounts: invs.Select(s => s.TotalAmount).ToList()
            );
            return ReliabilityScoringService.Evaluate(input);
        }).OrderBy(r => r.ReliabilityScore).ToList();

        return Ok(results);
    }

    [HttpGet("suppliers")]
    public async Task<ActionResult<IEnumerable<CreditScoreResult>>> GetSupplierScores()
    {
        var now = DateTime.UtcNow;
        var suppliers = await _db.Suppliers.OrderBy(s => s.Id).ToListAsync();
        var stockIns = await _db.StockIns
            .Where(s => s.Status == VoucherStatus.Confirmed)
            .ToListAsync();
        var returns = await _db.StockReturns
            .Where(r => r.ReturnType == ReturnTypes.PurchaseReturn && r.SupplierId.HasValue)
            .ToListAsync();

        var results = suppliers.Select(s =>
        {
            var invs = stockIns.Where(i => i.SupplierId == s.Id).ToList();
            var rets = returns.Where(r => r.SupplierId == s.Id).ToList();

            int onTime = invs.Count(i =>
            {
                var remaining = Math.Max(0, i.TotalAmount - i.PaidAmount - i.ReturnedAmount);
                return remaining == 0 || !i.DueDate.HasValue || i.DueDate.Value >= now;
            });

            var overdueList = invs.Where(i =>
            {
                var remaining = Math.Max(0, i.TotalAmount - i.PaidAmount - i.ReturnedAmount);
                return remaining > 0 && i.DueDate.HasValue && i.DueDate.Value < now;
            }).ToList();

            double avgOverdueDays = overdueList.Count > 0
                ? overdueList.Average(i => (now - i.DueDate!.Value).TotalDays)
                : 0.0;

            var input = new CreditFeatureInput(
                PartnerId: s.Id,
                PartnerType: PaymentTargetTypes.Supplier,
                Code: s.Code,
                Name: s.Name,
                CurrentDebt: s.CurrentDebt,
                CurrentDebtLimit: s.DebtLimit,
                TotalInvoices: invs.Count,
                OnTimeInvoices: onTime,
                OverdueInvoices: overdueList.Count,
                AvgOverdueDays: avgOverdueDays,
                TotalVolume: invs.Sum(i => i.TotalAmount),
                TotalReturnAmount: rets.Sum(r => r.TotalAmount),
                OrderAmounts: invs.Select(i => i.TotalAmount).ToList()
            );
            return ReliabilityScoringService.Evaluate(input);
        }).OrderBy(r => r.ReliabilityScore).ToList();

        return Ok(results);
    }

    [HttpPost("apply-limit")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
    public async Task<IActionResult> ApplyLimit([FromBody] ApplyCreditLimitRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        if (request.PartnerType == PaymentTargetTypes.Customer)
        {
            var customer = await _db.Customers.FindAsync(request.PartnerId);
            if (customer == null) return NotFound(new { message = "Khách hàng không tồn tại." });

            var oldLimit = customer.DebtLimit;
            customer.DebtLimit = request.NewDebtLimit;
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "ApplyCreditLimit",
                EntityType = "Customer",
                EntityId = customer.Code,
                Details = $"Cập nhật hạn mức tín dụng từ {oldLimit:N0} -> {request.NewDebtLimit:N0}. {request.Note}",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });
            await _db.SaveChangesAsync();
            return Ok(new { message = $"Đã cập nhật hạn mức cho '{customer.Name}' thành {request.NewDebtLimit:N0} VNĐ." });
        }
        else if (request.PartnerType == PaymentTargetTypes.Supplier)
        {
            var supplier = await _db.Suppliers.FindAsync(request.PartnerId);
            if (supplier == null) return NotFound(new { message = "Nhà cung cấp không tồn tại." });

            var oldLimit = supplier.DebtLimit;
            supplier.DebtLimit = request.NewDebtLimit;
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "ApplyCreditLimit",
                EntityType = "Supplier",
                EntityId = supplier.Code,
                Details = $"Cập nhật hạn mức tín dụng từ {oldLimit:N0} -> {request.NewDebtLimit:N0}. {request.Note}",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });
            await _db.SaveChangesAsync();
            return Ok(new { message = $"Đã cập nhật hạn mức cho '{supplier.Name}' thành {request.NewDebtLimit:N0} VNĐ." });
        }

        return BadRequest(new { message = "PartnerType phải là Customer hoặc Supplier." });
    }
}
