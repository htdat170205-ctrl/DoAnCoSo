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
public class CustomersController : ControllerBase
{
    private readonly AppDbContext _db;
    public CustomersController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetAll() =>
        Ok(await _db.Customers.OrderBy(c => c.Id).ToListAsync());

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
    public async Task<IActionResult> Create([FromBody] PartnerRequest request)
    {
        if (await _db.Customers.AnyAsync(c => c.Code == request.Code))
            return BadRequest(new { message = "Mã khách hàng đã tồn tại." });

        var entity = new Customer
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            Phone = request.Phone?.Trim(),
            Email = request.Email?.Trim(),
            Address = request.Address?.Trim(),
            DebtLimit = request.DebtLimit
        };
        _db.Customers.Add(entity);
        await _db.SaveChangesAsync();
        return Ok(entity);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
    public async Task<IActionResult> Update(int id, [FromBody] PartnerRequest request)
    {
        var entity = await _db.Customers.FindAsync(id);
        if (entity == null) return NotFound();

        if (await _db.Customers.AnyAsync(c => c.Code == request.Code && c.Id != id))
            return BadRequest(new { message = "Mã khách hàng đã tồn tại." });

        var oldDebtLimit = entity.DebtLimit;
        entity.Code = request.Code.Trim();
        entity.Name = request.Name.Trim();
        entity.Phone = request.Phone?.Trim();
        entity.Email = request.Email?.Trim();
        entity.Address = request.Address?.Trim();
        entity.DebtLimit = request.DebtLimit;

        if (oldDebtLimit != request.DebtLimit && int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "UPDATE_DEBT_LIMIT",
                EntityType = "Customer",
                EntityId = entity.Id.ToString(),
                Details = $"Đổi hạn mức nợ KH {entity.Code}: {oldDebtLimit:N0} -> {request.DebtLimit:N0}",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { message = "Dữ liệu khách hàng đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        return Ok(entity);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
    public async Task<IActionResult> Delete(int id)
    {
        var entity = await _db.Customers.FindAsync(id);
        if (entity == null) return NotFound();
        if (await _db.StockOuts.AnyAsync(s => s.CustomerId == id))
            return BadRequest(new { message = "Không thể xóa khách hàng đã có phiếu xuất." });

        _db.Customers.Remove(entity);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { message = "Dữ liệu khách hàng đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        return NoContent();
    }
}
