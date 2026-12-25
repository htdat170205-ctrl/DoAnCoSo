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
public class SuppliersController : ControllerBase
{
    private readonly AppDbContext _db;
    public SuppliersController(AppDbContext db) => _db = db;

    [HttpGet("options")]
    public async Task<IActionResult> GetOptions() =>
        Ok(await _db.Suppliers.OrderBy(s => s.Id).Select(s => new { s.Id, s.Code, s.Name }).ToListAsync());

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.Suppliers.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(s =>
                s.Code.ToLower().Contains(term) ||
                s.Name.ToLower().Contains(term) ||
                (s.Phone != null && s.Phone.ToLower().Contains(term)) ||
                (s.Email != null && s.Email.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(s => s.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .ToListAsync();

        return Ok(new PagedResult<Supplier>(items, totalCount, pNum, pSize));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
    public async Task<IActionResult> Create([FromBody] PartnerRequest request)
    {
        if (await _db.Suppliers.AnyAsync(s => s.Code == request.Code))
            return BadRequest(new { message = "Mã nhà cung cấp đã tồn tại." });

        var entity = new Supplier
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            Phone = request.Phone?.Trim(),
            Email = request.Email?.Trim(),
            Address = request.Address?.Trim(),
            DebtLimit = request.DebtLimit
        };
        _db.Suppliers.Add(entity);
        await _db.SaveChangesAsync();
        return Ok(entity);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
    public async Task<IActionResult> Update(int id, [FromBody] PartnerRequest request)
    {
        var entity = await _db.Suppliers.FindAsync(id);
        if (entity == null) return NotFound();

        if (await _db.Suppliers.AnyAsync(s => s.Code == request.Code && s.Id != id))
            return BadRequest(new { message = "Mã nhà cung cấp đã tồn tại." });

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
                EntityType = "Supplier",
                EntityId = entity.Id.ToString(),
                Details = $"Đổi hạn mức nợ NCC {entity.Code}: {oldDebtLimit:N0} -> {request.DebtLimit:N0}",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { message = "Dữ liệu nhà cung cấp đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        return Ok(entity);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Accountant}")]
    public async Task<IActionResult> Delete(int id)
    {
        var entity = await _db.Suppliers.FindAsync(id);
        if (entity == null) return NotFound();
        if (await _db.StockIns.AnyAsync(s => s.SupplierId == id))
            return BadRequest(new { message = "Không thể xóa nhà cung cấp đã có phiếu nhập." });

        _db.Suppliers.Remove(entity);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { message = "Dữ liệu nhà cung cấp đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        return NoContent();
    }
}
