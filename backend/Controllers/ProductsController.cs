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
public class ProductsController : ControllerBase
{
    private readonly AppDbContext _db;
    public ProductsController(AppDbContext db) => _db = db;

    [HttpGet("options")]
    public async Task<IActionResult> GetOptions()
    {
        var items = await _db.Products
            .Include(p => p.Unit)
            .Include(p => p.Category)
            .OrderBy(p => p.Id)
            .Select(p => new
            {
                p.Id,
                p.Sku,
                p.Name,
                p.CategoryId,
                CategoryName = p.Category.Name,
                RequiresExpiryDate = p.Category.RequiresExpiryDate,
                p.UnitId,
                UnitName = p.Unit.Name,
                p.Specification,
                p.IsActive
            })
            .ToListAsync();
        return Ok(items);
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? warehouseId,
        [FromQuery] string? search,
        [FromQuery] bool lowStockOnly = false,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);

        var query = _db.Products.AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p => p.Sku.ToLower().Contains(term) || p.Name.ToLower().Contains(term));
        }

        int totalCount;
        List<Product> products;

        if (lowStockOnly)
        {
            var candidates = await query
                .OrderBy(p => p.Id)
                .Select(p => new
                {
                    p.Id,
                    p.MinStockLevel,
                    Batches = p.Batches
                        .Where(b => !warehouseId.HasValue || b.WarehouseId == warehouseId.Value)
                        .Select(b => b.RemainingQuantity)
                        .ToList()
                })
                .ToListAsync();

            var matchingIds = candidates
                .Where(c => c.Batches.Sum() <= c.MinStockLevel)
                .Select(c => c.Id)
                .ToList();

            totalCount = matchingIds.Count;
            var pageIds = matchingIds.Skip((pNum - 1) * pSize).Take(pSize).ToList();

            products = pageIds.Count == 0
                ? new List<Product>()
                : await _db.Products
                    .Include(p => p.Category)
                    .Include(p => p.Unit)
                    .Include(p => p.Batches)
                    .ThenInclude(b => b.Warehouse)
                    .Where(p => pageIds.Contains(p.Id))
                    .OrderBy(p => p.Id)
                    .ToListAsync();
        }
        else
        {
            totalCount = await query.CountAsync();
            products = await query
                .Include(p => p.Category)
                .Include(p => p.Unit)
                .Include(p => p.Batches)
                .ThenInclude(b => b.Warehouse)
                .OrderBy(p => p.Id)
                .Skip((pNum - 1) * pSize)
                .Take(pSize)
                .ToListAsync();
        }

        var now = DateTime.UtcNow;
        var items = products.Select(p =>
        {
            var batches = warehouseId.HasValue
                ? p.Batches.Where(b => b.WarehouseId == warehouseId.Value).ToList()
                : p.Batches.ToList();
            var totalQty = batches.Sum(b => b.RemainingQuantity);
            var isLowStock = totalQty <= p.MinStockLevel;

            return new
            {
                p.Id,
                p.Sku,
                p.Name,
                p.CategoryId,
                CategoryName = p.Category.Name,
                RequiresExpiryDate = p.Category.RequiresExpiryDate,
                p.UnitId,
                UnitName = p.Unit.Name,
                p.Specification,
                p.MinStockLevel,
                p.IsActive,
                TotalStock = totalQty,
                IsLowStock = isLowStock,
                Batches = batches.OrderBy(b => b.ImportDate).ThenBy(b => b.Id).Select(b => new
                {
                    b.Id,
                    b.BatchCode,
                    b.Barcode,
                    b.WarehouseId,
                    WarehouseName = b.Warehouse.Name,
                    b.ImportPrice,
                    b.SalePrice,
                    b.InitialQuantity,
                    b.RemainingQuantity,
                    b.ReservedQuantity,
                    AvailableQuantity = b.RemainingQuantity - b.ReservedQuantity,
                    b.ImportDate,
                    b.ManufactureDate,
                    b.ExpiryDate,
                    RemainingLifePercent = Services.ShelfLifeHelper.CalculateRemainingLifePercent(b.ManufactureDate, b.ExpiryDate, now),
                    IsExpired = Services.ShelfLifeHelper.IsExpired(b.ExpiryDate, now),
                    IsNearExpiry = Services.ShelfLifeHelper.IsNearExpiry(b.ManufactureDate, b.ExpiryDate, now)
                })
            };
        }).ToList();

        return Ok(new PagedResult<object>(items, totalCount, pNum, pSize));
    }

    [HttpGet("batches")]
    public async Task<IActionResult> GetAvailableBatches([FromQuery] int? warehouseId, [FromQuery] bool inStockOnly = true)
    {
        var query = _db.InventoryBatches
            .Include(b => b.Product).ThenInclude(p => p.Unit)
            .Include(b => b.Warehouse)
            .AsQueryable();

        if (warehouseId.HasValue)
            query = query.Where(b => b.WarehouseId == warehouseId.Value);

        if (inStockOnly)
            query = query.Where(b => b.RemainingQuantity > 0);

        var now = DateTime.UtcNow;
        var raw = await query
            .OrderBy(b => b.ImportDate)
            .Select(b => new
            {
                b.Id,
                b.BatchCode,
                b.Barcode,
                b.WarehouseId,
                WarehouseName = b.Warehouse.Name,
                b.ProductId,
                ProductSku = b.Product.Sku,
                ProductName = b.Product.Name,
                ProductSpecification = b.Product.Specification,
                UnitName = b.Product.Unit.Name,
                b.ImportPrice,
                b.SalePrice,
                b.InitialQuantity,
                b.RemainingQuantity,
                b.ReservedQuantity,
                AvailableQuantity = b.RemainingQuantity - b.ReservedQuantity,
                b.ImportDate,
                b.ManufactureDate,
                b.ExpiryDate
            })
            .ToListAsync();

        var list = raw.Select(b => new
        {
            b.Id,
            b.BatchCode,
            b.Barcode,
            b.WarehouseId,
            b.WarehouseName,
            b.ProductId,
            b.ProductSku,
            b.ProductName,
            b.ProductSpecification,
            b.UnitName,
            b.ImportPrice,
            b.SalePrice,
            b.InitialQuantity,
            b.RemainingQuantity,
            b.ReservedQuantity,
            b.AvailableQuantity,
            b.ImportDate,
            b.ManufactureDate,
            b.ExpiryDate,
            RemainingLifePercent = Services.ShelfLifeHelper.CalculateRemainingLifePercent(b.ManufactureDate, b.ExpiryDate, now),
            IsExpired = Services.ShelfLifeHelper.IsExpired(b.ExpiryDate, now),
            IsNearExpiry = Services.ShelfLifeHelper.IsNearExpiry(b.ManufactureDate, b.ExpiryDate, now)
        }).ToList();

        return Ok(list);
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create([FromBody] ProductRequest request)
    {
        if (await _db.Products.AnyAsync(p => p.Sku == request.Sku))
            return BadRequest(new { message = "Mã SKU đã tồn tại." });

        var product = new Product
        {
            Sku = request.Sku.Trim(),
            Name = request.Name.Trim(),
            CategoryId = request.CategoryId,
            UnitId = request.UnitId,
            Specification = request.Specification.Trim(),
            MinStockLevel = request.MinStockLevel,
            IsActive = request.IsActive
        };
        _db.Products.Add(product);
        await _db.SaveChangesAsync();
        return Ok(product);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Update(int id, [FromBody] ProductRequest request)
    {
        var product = await _db.Products.FindAsync(id);
        if (product == null) return NotFound();

        if (await _db.Products.AnyAsync(p => p.Sku == request.Sku && p.Id != id))
            return BadRequest(new { message = "Mã SKU đã tồn tại." });

        product.Sku = request.Sku.Trim();
        product.Name = request.Name.Trim();
        product.CategoryId = request.CategoryId;
        product.UnitId = request.UnitId;
        product.Specification = request.Specification.Trim();
        product.MinStockLevel = request.MinStockLevel;
        product.IsActive = request.IsActive;
        await _db.SaveChangesAsync();
        return Ok(product);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Delete(int id)
    {
        var product = await _db.Products.FindAsync(id);
        if (product == null) return NotFound();

        if (await _db.InventoryBatches.AnyAsync(b => b.ProductId == id))
            return BadRequest(new { message = "Không thể xóa sản phẩm đã có lô hàng nhập kho." });

        _db.Products.Remove(product);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
