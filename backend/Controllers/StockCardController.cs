using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class StockCardController : ControllerBase
{
    private readonly AppDbContext _db;
    public StockCardController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetEntries([FromQuery] int? warehouseId, [FromQuery] int? productId)
    {
        var query = _db.StockCardEntries
            .Include(e => e.Warehouse)
            .Include(e => e.Product)
            .Include(e => e.InventoryBatch)
            .Include(e => e.CreatedByUser)
            .AsQueryable();

        if (warehouseId.HasValue) query = query.Where(e => e.WarehouseId == warehouseId.Value);
        if (productId.HasValue) query = query.Where(e => e.ProductId == productId.Value);

        var entries = await query
            .OrderByDescending(e => e.CreatedAt)
            .ThenByDescending(e => e.Id)
            .Take(500)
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

        return Ok(entries);
    }
}
