using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Services;

public record PlannedBatchAllocation(
    int ProductId,
    string ProductSku,
    string ProductName,
    int InventoryBatchId,
    string BatchCode,
    string Barcode,
    DateTime? ManufactureDate,
    DateTime? ExpiryDate,
    decimal Quantity,
    decimal UnitPrice,
    decimal TotalPrice
);

public record StockOutPlanResult(
    List<PlannedBatchAllocation> Allocations,
    string? Warning
);

public static class StockOutAllocationService
{
    public static async Task<StockOutPlanResult> PlanAsync(AppDbContext db, CreateStockOutRequest request, DateTime nowUtc)
    {
        var allocations = new List<PlannedBatchAllocation>();
        var warnings = new List<string>();
        var mode = (request.ExportMode ?? "MANUAL").ToUpperInvariant();

        if (mode is "FIFO" or "FEFO")
        {
            var prodIds = request.Details
                .Where(d => d.ProductId.HasValue)
                .Select(d => d.ProductId!.Value)
                .Distinct()
                .ToList();

            var products = await db.Products
                .Where(p => prodIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id);

            var warehouseBatches = await db.InventoryBatches
                .Include(b => b.Product)
                .Where(b => b.WarehouseId == request.WarehouseId
                    && prodIds.Contains(b.ProductId)
                    && (b.RemainingQuantity - b.ReservedQuantity) > 0
                    && (!b.ExpiryDate.HasValue || b.ExpiryDate.Value >= nowUtc))
                .ToListAsync();

            var availMap = warehouseBatches.ToDictionary(b => b.Id, b => b.RemainingQuantity - b.ReservedQuantity);

            foreach (var item in request.Details)
            {
                if (!item.ProductId.HasValue || !products.TryGetValue(item.ProductId.Value, out var prod))
                    continue;

                var ordered = mode == "FEFO"
                    ? warehouseBatches
                        .Where(b => b.ProductId == prod.Id && availMap[b.Id] > 0)
                        .OrderBy(b => b.ExpiryDate ?? DateTime.MaxValue)
                        .ThenBy(b => b.ImportDate)
                        .ThenBy(b => b.Id)
                        .ToList()
                    : warehouseBatches
                        .Where(b => b.ProductId == prod.Id && availMap[b.Id] > 0)
                        .OrderBy(b => b.ImportDate)
                        .ThenBy(b => b.Id)
                        .ToList();

                var need = item.Quantity;
                foreach (var b in ordered)
                {
                    if (need <= 0) break;
                    var take = Math.Min(need, availMap[b.Id]);
                    if (take <= 0) continue;
                    availMap[b.Id] -= take;
                    need -= take;
                    var price = item.UnitPrice.HasValue && item.UnitPrice.Value > 0 ? item.UnitPrice.Value : b.SalePrice;
                    allocations.Add(new PlannedBatchAllocation(
                        prod.Id,
                        prod.Sku,
                        prod.Name,
                        b.Id,
                        b.BatchCode,
                        b.Barcode,
                        b.ManufactureDate,
                        b.ExpiryDate,
                        take,
                        price,
                        take * price));
                }

                if (need > 0)
                {
                    warnings.Add($"Sản phẩm '{prod.Name}' thiếu {need:N2} so với tồn khả dụng hiện tại.");
                }
            }
        }
        else
        {
            var batchIds = request.Details
                .Where(d => d.InventoryBatchId.HasValue)
                .Select(d => d.InventoryBatchId!.Value)
                .Distinct()
                .ToList();

            var batches = await db.InventoryBatches
                .Include(b => b.Product)
                .Where(b => batchIds.Contains(b.Id))
                .ToDictionaryAsync(b => b.Id);

            foreach (var item in request.Details)
            {
                if (!item.InventoryBatchId.HasValue || !batches.TryGetValue(item.InventoryBatchId.Value, out var b))
                    continue;

                var price = item.UnitPrice.HasValue && item.UnitPrice.Value > 0 ? item.UnitPrice.Value : b.SalePrice;
                allocations.Add(new PlannedBatchAllocation(
                    b.ProductId,
                    b.Product.Sku,
                    b.Product.Name,
                    b.Id,
                    b.BatchCode,
                    b.Barcode,
                    b.ManufactureDate,
                    b.ExpiryDate,
                    item.Quantity,
                    price,
                    item.Quantity * price));

                var avail = request.ReservationId.HasValue ? b.RemainingQuantity : (b.RemainingQuantity - b.ReservedQuantity);
                if (avail < item.Quantity)
                    warnings.Add($"Lô '{b.BatchCode}' không đủ tồn khả dụng (khả dụng: {avail:N2}, xuất: {item.Quantity:N2}).");
            }
        }

        return new StockOutPlanResult(allocations, warnings.Count > 0 ? string.Join(" ", warnings) : null);
    }
}
