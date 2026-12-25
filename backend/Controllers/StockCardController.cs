using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class StockCardController : ControllerBase
{
    private readonly AppDbContext _db;
    public StockCardController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetEntries(
        [FromQuery] int? warehouseId = null,
        [FromQuery] int? productId = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.StockCardEntries
            .Include(e => e.Warehouse)
            .Include(e => e.Product)
            .Include(e => e.InventoryBatch)
            .Include(e => e.CreatedByUser)
            .AsQueryable();

        if (warehouseId.HasValue) query = query.Where(e => e.WarehouseId == warehouseId.Value);
        if (productId.HasValue) query = query.Where(e => e.ProductId == productId.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(e =>
                e.ReferenceCode.ToLower().Contains(term) ||
                e.BatchCode.ToLower().Contains(term) ||
                e.Product.Sku.ToLower().Contains(term) ||
                e.Product.Name.ToLower().Contains(term) ||
                (e.Note != null && e.Note.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var entries = await query
            .OrderByDescending(e => e.CreatedAt)
            .ThenByDescending(e => e.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .Select(e => new
            {
                e.Id,
                e.WarehouseId,
                WarehouseName = e.Warehouse.Name,
                e.ProductId,
                ProductSku = e.Product.Sku,
                ProductName = e.Product.Name,
                e.BatchCode,
                Barcode = e.InventoryBatch.Barcode,
                e.TransactionType,
                e.ReferenceCode,
                e.QuantityChange,
                e.BalanceAfter,
                e.Note,
                CreatedBy = e.CreatedByUser.FullName,
                e.CreatedAt
            })
            .ToListAsync();

        return Ok(new PagedResult<object>(entries.Cast<object>().ToList(), totalCount, pNum, pSize));
    }
}
