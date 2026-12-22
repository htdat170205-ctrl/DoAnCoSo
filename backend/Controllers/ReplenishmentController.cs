using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ReplenishmentController : ControllerBase
{
    private readonly AppDbContext _db;
    public ReplenishmentController(AppDbContext db) => _db = db;

    [HttpGet("suggestions")]
    public async Task<IActionResult> GetSuggestions(
        [FromQuery] int? warehouseId,
        [FromQuery] int lookbackDays = 90,
        [FromQuery] int leadTimeDays = 5,
        [FromQuery] double serviceLevel = 0.95,
        [FromQuery] decimal orderingCost = 200000,
        [FromQuery] double holdingRate = 0.20)
    {
        lookbackDays = Math.Clamp(lookbackDays, 7, 365);
        leadTimeDays = Math.Clamp(leadTimeDays, 1, 60);

        var now = DateTime.UtcNow;
        var startDate = now.Date.AddDays(-(lookbackDays - 1));
        var products = await _db.Products
            .Include(p => p.Unit)
            .Include(p => p.Batches)
            .Where(p => p.IsActive)
            .OrderBy(p => p.Id)
            .ToListAsync();

        var outQuery = _db.StockOutDetails
            .Include(d => d.StockOut)
            .Where(d => d.StockOut.Status == VoucherStatus.Confirmed && d.StockOut.ExportDate >= startDate);
        if (warehouseId.HasValue)
            outQuery = outQuery.Where(d => d.StockOut.WarehouseId == warehouseId.Value);

        var outDetails = await outQuery
            .Select(d => new { d.ProductId, Date = d.StockOut.ExportDate.Date, d.Quantity })
            .ToListAsync();

        var lastImports = await _db.StockInDetails
            .Include(d => d.StockIn).ThenInclude(s => s.Supplier)
            .Where(d => d.StockIn.Status == VoucherStatus.Confirmed)
            .OrderByDescending(d => d.StockIn.ImportDate)
            .Select(d => new
            {
                d.ProductId,
                d.ImportPrice,
                d.SalePrice,
                d.StockIn.SupplierId,
                SupplierName = d.StockIn.Supplier.Name
            })
            .ToListAsync();

        var suggestions = products.Select(p =>
        {
            var batches = warehouseId.HasValue
                ? p.Batches.Where(b => b.WarehouseId == warehouseId.Value).ToList()
                : p.Batches.ToList();

            var available = batches
                .Where(b => !b.ExpiryDate.HasValue || b.ExpiryDate.Value >= now)
                .Sum(b => Math.Max(0m, b.RemainingQuantity - b.ReservedQuantity));
            var reserved = batches.Sum(b => b.ReservedQuantity);

            var lastImp = lastImports.FirstOrDefault(x => x.ProductId == p.Id);
            var latestBatch = batches.OrderByDescending(b => b.ImportDate).FirstOrDefault();

            decimal lastImportPrice = lastImp?.ImportPrice ?? latestBatch?.ImportPrice ?? 0m;
            decimal lastSalePrice = lastImp?.SalePrice ?? latestBatch?.SalePrice ?? 0m;

            var prodOuts = outDetails
                .Where(o => o.ProductId == p.Id)
                .GroupBy(o => o.Date)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

            var dailySeries = new List<decimal>(lookbackDays);
            for (int i = 0; i < lookbackDays; i++)
            {
                var day = startDate.AddDays(i);
                dailySeries.Add(prodOuts.TryGetValue(day, out var q) ? q : 0m);
            }

            return InventoryOptimizationService.Calculate(new ReplenishmentInput(
                ProductId: p.Id,
                Sku: p.Sku,
                Name: p.Name,
                Specification: p.Specification,
                UnitName: p.Unit.Name,
                AvailableStock: available,
                ReservedStock: reserved,
                MinStockLevel: p.MinStockLevel,
                LastImportPrice: lastImportPrice,
                LastSalePrice: lastSalePrice,
                LastSupplierId: lastImp?.SupplierId,
                LastSupplierName: lastImp?.SupplierName,
                DailyOutQuantities: dailySeries,
                LeadTimeDays: leadTimeDays,
                ServiceLevel: serviceLevel,
                OrderingCost: orderingCost,
                HoldingRate: holdingRate
            ));
        })
        .OrderBy(s => s.Status switch
        {
            "CRITICAL" => 0,
            "REORDER" => 1,
            "OK" => 2,
            _ => 3
        })
        .ThenBy(s => s.DaysUntilStockout ?? int.MaxValue)
        .ToList();

        return Ok(new
        {
            parameters = new { warehouseId, lookbackDays, leadTimeDays, serviceLevel, orderingCost, holdingRate },
            summary = new
            {
                criticalCount = suggestions.Count(s => s.Status == "CRITICAL"),
                reorderCount = suggestions.Count(s => s.Status == "REORDER"),
                okCount = suggestions.Count(s => s.Status == "OK"),
                noDemandCount = suggestions.Count(s => s.Status == "NO_DEMAND"),
                totalSuggestedValue = suggestions.Sum(s => s.EstimatedOrderValue)
            },
            suggestions
        });
    }
}
