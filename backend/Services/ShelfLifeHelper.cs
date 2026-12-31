namespace WarehouseDebt.Api.Services;

public static class ShelfLifeHelper
{
    public const double NearExpiryThresholdPercent = 10.0;
    public const int LegacyNearExpiryDays = 30;

    /// <summary>
    /// Tính % vòng đời còn lại = (Hạn sử dụng - Hiện tại) / (Hạn sử dụng - Ngày sản xuất) * 100.
    /// Trả về null nếu thiếu ngày sản xuất hoặc hạn sử dụng.
    /// </summary>
    public static double? CalculateRemainingLifePercent(DateTime? manufactureDate, DateTime? expiryDate, DateTime nowUtc)
    {
        if (!manufactureDate.HasValue || !expiryDate.HasValue)
            return null;

        var totalDays = (expiryDate.Value - manufactureDate.Value).TotalDays;
        if (totalDays <= 0)
            return 0.0;

        var remainingDays = (expiryDate.Value - nowUtc).TotalDays;
        if (remainingDays <= 0)
            return 0.0;

        var percent = Math.Clamp(remainingDays / totalDays * 100.0, 0.0, 100.0);
        return Math.Round(percent, 1, MidpointRounding.AwayFromZero);
    }

    public static bool IsExpired(DateTime? expiryDate, DateTime nowUtc) =>
        expiryDate.HasValue && expiryDate.Value < nowUtc;

    /// <summary>
    /// Cảnh báo sắp/đã hết hạn dựa theo % vòng đời còn lại (&lt; 10%).
    /// Với lô cũ chưa có ngày sản xuất thì fallback về mốc 30 ngày.
    /// </summary>
    public static bool IsNearExpiry(
        DateTime? manufactureDate,
        DateTime? expiryDate,
        DateTime nowUtc,
        double thresholdPercent = NearExpiryThresholdPercent)
    {
        if (!expiryDate.HasValue)
            return false;

        if (expiryDate.Value < nowUtc)
            return true;

        var remainingPercent = CalculateRemainingLifePercent(manufactureDate, expiryDate, nowUtc);
        if (remainingPercent.HasValue)
            return remainingPercent.Value < thresholdPercent;

        return expiryDate.Value <= nowUtc.AddDays(LegacyNearExpiryDays);
    }
}
