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

    public static async Task<Dictionary<int, string>> DetectPendingConflictsAsync(
        AppDbContext db,
        IReadOnlyList<(int DraftId, string Code, CreateStockOutRequest Request, List<PlannedBatchAllocation> Allocations)> pendingPlans,
        DateTime nowUtc)
    {
        var nonReservation = pendingPlans.Where(p => !p.Request.ReservationId.HasValue).ToList();
        var warningsByDraft = new Dictionary<int, List<string>>();
        if (nonReservation.Count < 2) return new Dictionary<int, string>();

        // 1. Aggregate demand per (WarehouseId, ProductId) across all non-reservation pending drafts
        var productDemands = new Dictionary<(int WarehouseId, int ProductId), List<(int DraftId, decimal Qty)>>();
        // 2. Aggregate demand per InventoryBatchId across MANUAL non-reservation pending drafts
        var manualBatchDemands = new Dictionary<int, List<(int DraftId, decimal Qty)>>();

        foreach (var plan in nonReservation)
        {
            var mode = (plan.Request.ExportMode ?? "MANUAL").ToUpperInvariant();
            if (mode is "FIFO" or "FEFO")
            {
                foreach (var g in plan.Request.Details.Where(d => d.ProductId.HasValue).GroupBy(d => d.ProductId!.Value))
                {
                    var key = (plan.Request.WarehouseId, g.Key);
                    if (!productDemands.TryGetValue(key, out var list)) productDemands[key] = list = new();
                    list.Add((plan.DraftId, g.Sum(x => x.Quantity)));
                }
            }
            else
            {
                foreach (var g in plan.Allocations.GroupBy(a => a.ProductId))
                {
                    var key = (plan.Request.WarehouseId, g.Key);
                    if (!productDemands.TryGetValue(key, out var list)) productDemands[key] = list = new();
                    list.Add((plan.DraftId, g.Sum(x => x.Quantity)));
                }
                foreach (var g in plan.Request.Details.Where(d => d.InventoryBatchId.HasValue).GroupBy(d => d.InventoryBatchId!.Value))
                {
                    if (!manualBatchDemands.TryGetValue(g.Key, out var list)) manualBatchDemands[g.Key] = list = new();
                    list.Add((plan.DraftId, g.Sum(x => x.Quantity)));
                }
            }
        }

        var contestedProductKeys = productDemands.Where(kv => kv.Value.Count >= 2).Select(kv => kv.Key).ToList();
        var contestedBatchIds = manualBatchDemands.Where(kv => kv.Value.Count >= 2).Select(kv => kv.Key).ToList();

        if (contestedProductKeys.Count == 0 && contestedBatchIds.Count == 0)
            return new Dictionary<int, string>();

        var warehouseIds = contestedProductKeys.Select(k => k.WarehouseId).Distinct().ToList();
        var productIds = contestedProductKeys.Select(k => k.ProductId).Distinct().ToList();

        var productNames = productIds.Count > 0
            ? await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name)
            : new Dictionary<int, string>();

        var availableByWhProd = new Dictionary<(int WarehouseId, int ProductId), decimal>();
        if (contestedProductKeys.Count > 0)
        {
            var validBatches = await db.InventoryBatches
                .Where(b => warehouseIds.Contains(b.WarehouseId)
                    && productIds.Contains(b.ProductId)
                    && (b.RemainingQuantity - b.ReservedQuantity) > 0
                    && (!b.ExpiryDate.HasValue || b.ExpiryDate.Value >= nowUtc))
                .Select(b => new { b.WarehouseId, b.ProductId, Avail = b.RemainingQuantity - b.ReservedQuantity })
                .ToListAsync();

            foreach (var g in validBatches.GroupBy(b => (b.WarehouseId, b.ProductId)))
            {
                availableByWhProd[g.Key] = g.Sum(x => x.Avail);
            }
        }

        foreach (var key in contestedProductKeys)
        {
            var demands = productDemands[key];
            var totalPending = demands.Sum(x => x.Qty);
            var avail = availableByWhProd.TryGetValue(key, out var a) ? a : 0m;
            if (totalPending > avail)
            {
                var prodName = productNames.TryGetValue(key.ProductId, out var n) ? n : $"SP#{key.ProductId}";
                var msg = $"Tranh chấp tồn chờ duyệt: Sản phẩm '{prodName}' có {demands.Count} phiếu chờ duyệt cùng kho (tổng SL {totalPending:0.##}, tồn khả dụng {avail:0.##}). Duyệt phiếu trước có thể khiến phiếu sau thiếu hàng — dùng Đơn giữ chỗ nếu cần khóa tồn.";
                foreach (var (draftId, _) in demands)
                {
                    if (!warningsByDraft.TryGetValue(draftId, out var list)) warningsByDraft[draftId] = list = new();
                    list.Add(msg);
                }
            }
        }

        if (contestedBatchIds.Count > 0)
        {
            var batches = await db.InventoryBatches
                .Include(b => b.Product)
                .Where(b => contestedBatchIds.Contains(b.Id))
                .ToDictionaryAsync(b => b.Id);

            foreach (var batchId in contestedBatchIds)
            {
                if (!batches.TryGetValue(batchId, out var b)) continue;
                var demands = manualBatchDemands[batchId];
                var totalPending = demands.Sum(x => x.Qty);
                var avail = b.RemainingQuantity - b.ReservedQuantity;
                if (totalPending > avail)
                {
                    var msg = $"Tranh chấp lô chờ duyệt: Lô '{b.BatchCode}' ({b.Product.Name}) đang được chọn trong {demands.Count} phiếu chờ duyệt (tổng SL {totalPending:0.##}, khả dụng {avail:0.##}).";
                    foreach (var (draftId, _) in demands)
                    {
                        if (!warningsByDraft.TryGetValue(draftId, out var list)) warningsByDraft[draftId] = list = new();
                        list.Add(msg);
                    }
                }
            }
        }

        return warningsByDraft.ToDictionary(kv => kv.Key, kv => string.Join(" ", kv.Value.Distinct()));
    }
}
