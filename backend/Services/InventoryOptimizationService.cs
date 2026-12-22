namespace WarehouseDebt.Api.Services;

public record ReplenishmentInput(
    int ProductId,
    string Sku,
    string Name,
    string Specification,
    string UnitName,
    decimal AvailableStock,
    decimal ReservedStock,
    decimal MinStockLevel,
    decimal LastImportPrice,
    decimal LastSalePrice,
    int? LastSupplierId,
    string? LastSupplierName,
    IReadOnlyList<decimal> DailyOutQuantities, // Ordered oldest -> newest for lookback window
    int LeadTimeDays,
    double ServiceLevel,     // e.g. 0.90, 0.95, 0.99
    decimal OrderingCost,    // S: chi phí 1 lần đặt hàng (VNĐ)
    double HoldingRate       // h: tỷ lệ chi phí lưu kho/năm (VD 0.20 = 20%)
);

public record ReplenishmentSuggestion(
    int ProductId,
    string Sku,
    string Name,
    string Specification,
    string UnitName,
    decimal AvailableStock,
    decimal ReservedStock,
    decimal AvgDailyDemand,
    decimal EwmaDailyDemand,
    decimal DailyDemandStdDev,
    decimal SafetyStock,
    decimal ReorderPoint,
    decimal EoqQuantity,
    int? DaysUntilStockout,
    decimal SuggestedOrderQty,
    decimal EstimatedOrderValue,
    int? SuggestedSupplierId,
    string? SuggestedSupplierName,
    decimal LastImportPrice,
    decimal LastSalePrice,
    string Status, // CRITICAL | REORDER | OK | NO_DEMAND
    string Explanation
);

/// <summary>
/// Thuật toán Dự báo nhu cầu & Tối ưu tồn kho:
/// - Dự báo nhu cầu ngày bằng Exponentially Weighted Moving Average (EWMA, alpha = 0.3)
/// - Tồn kho an toàn: SS = Z * sigma_d * sqrt(LeadTime)
/// - Điểm đặt hàng lại: ROP = (D_ewma * LeadTime) + SS
/// - Lượng đặt hàng kinh tế tối ưu: EOQ = sqrt(2 * D_annual * S / H)
/// </summary>
public static class InventoryOptimizationService
{
    public static ReplenishmentSuggestion Calculate(ReplenishmentInput input)
    {
        int n = input.DailyOutQuantities.Count;
        decimal avgDaily = n > 0 ? input.DailyOutQuantities.Average() : 0m;

        // EWMA (alpha = 0.3): ưu tiên nhu cầu gần đây hơn quá khứ xa
        const double alpha = 0.3;
        double ewma = 0.0;
        if (n > 0)
        {
            ewma = (double)input.DailyOutQuantities[0];
            for (int i = 1; i < n; i++)
            {
                ewma = alpha * (double)input.DailyOutQuantities[i] + (1.0 - alpha) * ewma;
            }
        }
        // Blend 70% EWMA + 30% simple average for stability on sparse wholesale orders
        double forecastDaily = n > 0 ? (0.7 * ewma + 0.3 * (double)avgDaily) : 0.0;

        double variance = n > 1
            ? input.DailyOutQuantities.Average(q => Math.Pow((double)q - (double)avgDaily, 2))
            : 0.0;
        double stdDev = Math.Sqrt(variance);

        double zScore = input.ServiceLevel switch
        {
            >= 0.99 => 2.33,
            >= 0.95 => 1.65,
            _ => 1.28
        };

        double safetyStockRaw = zScore * stdDev * Math.Sqrt(Math.Max(1, input.LeadTimeDays));
        decimal safetyStock = Math.Max(input.MinStockLevel, Math.Ceiling((decimal)safetyStockRaw));

        decimal rop = Math.Ceiling((decimal)(forecastDaily * input.LeadTimeDays) + safetyStock);

        // EOQ = sqrt(2 * D_annual * S / H)
        decimal eoq = 0m;
        if (forecastDaily > 0 && input.LastImportPrice > 0 && input.HoldingRate > 0)
        {
            double dAnnual = forecastDaily * 365.0;
            double hCost = (double)input.LastImportPrice * input.HoldingRate;
            double eoqRaw = Math.Sqrt((2.0 * dAnnual * (double)input.OrderingCost) / hCost);
            eoq = Math.Max(1m, Math.Ceiling((decimal)eoqRaw));
        }

        int? daysUntilStockout = forecastDaily > 0.001
            ? (int)Math.Floor((double)input.AvailableStock / forecastDaily)
            : null;

        string status;
        decimal suggestedQty = 0m;
        if (forecastDaily <= 0.001 && input.AvailableStock > input.MinStockLevel)
        {
            status = "NO_DEMAND";
        }
        else if (input.AvailableStock <= safetyStock || (daysUntilStockout.HasValue && daysUntilStockout.Value <= input.LeadTimeDays))
        {
            status = "CRITICAL";
            decimal deficit = Math.Max(0m, rop + (decimal)(forecastDaily * 7.0) - input.AvailableStock);
            suggestedQty = Math.Max(eoq, Math.Ceiling(deficit));
        }
        else if (input.AvailableStock <= rop)
        {
            status = "REORDER";
            decimal deficit = Math.Max(0m, rop + (decimal)(forecastDaily * 7.0) - input.AvailableStock);
            suggestedQty = Math.Max(eoq, Math.Ceiling(deficit));
        }
        else
        {
            status = "OK";
        }

        decimal estValue = suggestedQty * input.LastImportPrice;

        string explanation = status switch
        {
            "CRITICAL" => $"CẦN NHẬP GẤP: Tồn khả dụng ({input.AvailableStock:N0}) đã chạm ngưỡng an toàn ({safetyStock:N0})" +
                          (daysUntilStockout.HasValue ? $", dự kiến hết hàng sau {daysUntilStockout} ngày (ngắn hơn Lead Time {input.LeadTimeDays} ngày)." : "."),
            "REORDER" => $"ĐẾN ĐIỂM ĐẶT HÀNG (ROP = {rop:N0}): Tồn khả dụng ({input.AvailableStock:N0}) ≤ ROP. Gợi ý đặt {suggestedQty:N0} (theo tối ưu EOQ = {eoq:N0}).",
            "NO_DEMAND" => $"Chưa phát sinh xuất kho trong kỳ phân tích. Tồn khả dụng hiện tại: {input.AvailableStock:N0}.",
            _ => $"An toàn: Tồn khả dụng ({input.AvailableStock:N0}) cao hơn ROP ({rop:N0})" +
                 (daysUntilStockout.HasValue ? $", đủ bán khoảng {daysUntilStockout} ngày." : ".")
        };

        return new ReplenishmentSuggestion(
            input.ProductId,
            input.Sku,
            input.Name,
            input.Specification,
            input.UnitName,
            input.AvailableStock,
            input.ReservedStock,
            Math.Round(avgDaily, 2),
            Math.Round((decimal)forecastDaily, 2),
            Math.Round((decimal)stdDev, 2),
            safetyStock,
            rop,
            eoq,
            daysUntilStockout,
            suggestedQty,
            estValue,
            input.LastSupplierId,
            input.LastSupplierName,
            input.LastImportPrice,
            input.LastSalePrice,
            status,
            explanation
        );
    }
}
