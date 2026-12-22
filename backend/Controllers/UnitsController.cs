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
public class UnitsController : ControllerBase
{
    private readonly AppDbContext _db;
    public UnitsController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetAll() =>
        Ok(await _db.Units.OrderBy(u => u.Name).ToListAsync());

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create([FromBody] UnitRequest request)
    {
        if (await _db.Units.AnyAsync(u => u.Name == request.Name))
            return BadRequest(new { message = "Đơn vị tính đã tồn tại." });

        var entity = new Unit { Name = request.Name.Trim(), Symbol = request.Symbol?.Trim() };
        _db.Units.Add(entity);
        await _db.SaveChangesAsync();
        return Ok(entity);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Update(int id, [FromBody] UnitRequest request)
    {
        var entity = await _db.Units.FindAsync(id);
        if (entity == null) return NotFound();

        entity.Name = request.Name.Trim();
        entity.Symbol = request.Symbol?.Trim();
        await _db.SaveChangesAsync();
        return Ok(entity);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Delete(int id)
    {
        var entity = await _db.Units.FindAsync(id);
        if (entity == null) return NotFound();
        if (await _db.Products.AnyAsync(p => p.UnitId == id))
            return BadRequest(new { message = "Không thể xóa đơn vị tính đang được sử dụng." });

        _db.Units.Remove(entity);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
