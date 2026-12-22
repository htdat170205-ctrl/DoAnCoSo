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
public class CategoriesController : ControllerBase
{
    private readonly AppDbContext _db;
    public CategoriesController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetAll() =>
        Ok(await _db.Categories.OrderBy(c => c.Name).ToListAsync());

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create([FromBody] CategoryRequest request)
    {
        if (await _db.Categories.AnyAsync(c => c.Name == request.Name))
            return BadRequest(new { message = "Tên loại sản phẩm đã tồn tại." });

        var entity = new Category { Name = request.Name.Trim(), Description = request.Description?.Trim() };
        _db.Categories.Add(entity);
        await _db.SaveChangesAsync();
        return Ok(entity);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Update(int id, [FromBody] CategoryRequest request)
    {
        var entity = await _db.Categories.FindAsync(id);
        if (entity == null) return NotFound();

        entity.Name = request.Name.Trim();
        entity.Description = request.Description?.Trim();
        await _db.SaveChangesAsync();
        return Ok(entity);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Delete(int id)
    {
        var entity = await _db.Categories.FindAsync(id);
        if (entity == null) return NotFound();
        if (await _db.Products.AnyAsync(p => p.CategoryId == id))
            return BadRequest(new { message = "Không thể xóa loại đang có sản phẩm." });

        _db.Categories.Remove(entity);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
