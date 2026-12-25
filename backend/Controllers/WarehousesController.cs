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
public class WarehousesController : ControllerBase
{
    private readonly AppDbContext _db;

    public WarehousesController(AppDbContext db) => _db = db;

    [HttpGet("options")]
    public async Task<IActionResult> GetOptions() =>
        Ok(await _db.Warehouses.OrderBy(w => w.Id).Select(w => new { w.Id, w.Code, w.Name, w.IsActive }).ToListAsync());

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] int? page = null, [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.Warehouses.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(w =>
                w.Code.ToLower().Contains(term) ||
                w.Name.ToLower().Contains(term) ||
                (w.Address != null && w.Address.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(w => w.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .ToListAsync();

        return Ok(new PagedResult<Warehouse>(items, totalCount, pNum, pSize));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create([FromBody] WarehouseRequest request)
    {
        if (await _db.Warehouses.AnyAsync(w => w.Code == request.Code))
            return BadRequest(new { message = "Mã kho đã tồn tại." });

        var entity = new Warehouse
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            Address = request.Address?.Trim(),
            IsActive = request.IsActive
        };
        _db.Warehouses.Add(entity);
        await _db.SaveChangesAsync();
        return Ok(entity);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Update(int id, [FromBody] WarehouseRequest request)
    {
        var entity = await _db.Warehouses.FindAsync(id);
        if (entity == null) return NotFound();

        if (await _db.Warehouses.AnyAsync(w => w.Code == request.Code && w.Id != id))
            return BadRequest(new { message = "Mã kho đã tồn tại." });

        entity.Code = request.Code.Trim();
        entity.Name = request.Name.Trim();
        entity.Address = request.Address?.Trim();
        entity.IsActive = request.IsActive;
        await _db.SaveChangesAsync();
        return Ok(entity);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var entity = await _db.Warehouses.FindAsync(id);
        if (entity == null) return NotFound();

        var hasRefs = await _db.InventoryBatches.AnyAsync(b => b.WarehouseId == id && b.RemainingQuantity > 0)
            || await _db.StockIns.AnyAsync(s => s.WarehouseId == id)
            || await _db.StockOuts.AnyAsync(s => s.WarehouseId == id);
        if (hasRefs) return BadRequest(new { message = "Không thể xóa kho đã có dữ liệu phát sinh hoặc tồn kho." });

        _db.Warehouses.Remove(entity);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
