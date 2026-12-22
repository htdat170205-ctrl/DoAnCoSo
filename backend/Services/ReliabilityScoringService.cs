namespace WarehouseDebt.Api.Services;

public record CreditFeatureInput(
    int PartnerId,
    string PartnerType, // "Customer" | "Supplier"
    string Code,
    string Name,
    decimal CurrentDebt,
    decimal CurrentDebtLimit,
    int TotalInvoices,
    int OnTimeInvoices,
    int OverdueInvoices,
    double AvgOverdueDays,
    decimal TotalVolume,
    decimal TotalReturnAmount,
    IReadOnlyList<decimal> OrderAmounts
);

public record FeatureContribution(
    string Feature,
    string RawValue,
    double ImpactPoints
);

public record CreditScoreResult(
    int PartnerId,
    string PartnerType,
    string Code,
    string Name,
    decimal CurrentDebt,
    decimal CurrentDebtLimit,
    int ReliabilityScore,
    string Grade,          // A | B | C | D
    string RiskLevel,      // Low | Medium | High | Critical
    double OnTimeRate,     // 0..100 %
    int OverdueCount,
    double AvgOverdueDays,
    double ReturnRate,     // 0..100 %
    double OrderVolatilityCv, // Coefficient of variation
    decimal AvgOrderValue,
    decimal SuggestedDebtLimit,
    string RecommendationAction, // INCREASE | KEEP | DECREASE | FREEZE
    string AiSummary,
    List<string> Reasons,
    List<FeatureContribution> Contributions
);

/// <summary>
/// Mô hình Local AI / Scoring nhẹ chạy hoàn toàn offline:
/// 1. Trích xuất 4 nhóm đặc trưng hành vi (Đúng hạn, Tần suất/Mức độ trễ, Tỷ lệ hoàn hàng, Độ biến động đơn hàng CV).
/// 2. Tính xác suất rủi ro bằng hàm Logistic (Sigmoid) và quy đổi sang thang điểm 0-100.
/// 3. Giải thích đóng góp từng đặc trưng (Additive Feature Attribution) và đề xuất hạn mức tín dụng động.
/// </summary>
public static class ReliabilityScoringService
{
    public static CreditScoreResult Evaluate(CreditFeatureInput input)
    {
        if (input.TotalInvoices == 0)
        {
            var defaultLimit = input.CurrentDebtLimit > 0 ? input.CurrentDebtLimit : 30_000_000m;
            return new CreditScoreResult(
                input.PartnerId, input.PartnerType, input.Code, input.Name,
                input.CurrentDebt, input.CurrentDebtLimit,
                ReliabilityScore: 70, Grade: "B", RiskLevel: "Medium",
                OnTimeRate: 100, OverdueCount: 0, AvgOverdueDays: 0,
                ReturnRate: 0, OrderVolatilityCv: 0, AvgOrderValue: 0,
                SuggestedDebtLimit: defaultLimit,
                RecommendationAction: "KEEP",
                AiSummary: "Chưa có lịch sử giao dịch công nợ. Áp dụng điểm khởi tạo trung bình (70/100) và giữ nguyên hạn mức cơ bản.",
                Reasons: new List<string> { "Đối tác mới, chưa phát sinh hóa đơn để đánh giá lịch sử trả nợ." },
                Contributions: new List<FeatureContribution>
                {
                    new("Điểm cơ sở (Prior)", "Khởi tạo", 70)
                }
            );
        }

        double onTimeRate = (double)input.OnTimeInvoices / input.TotalInvoices; // 0..1
        double lateFreq = (double)input.OverdueInvoices / input.TotalInvoices;  // 0..1
        double returnRate = input.TotalVolume > 0
            ? Math.Min(1.0, (double)(input.TotalReturnAmount / input.TotalVolume))
            : 0.0;

        var (meanOrder, cvOrder) = ComputeMeanAndCv(input.OrderAmounts);
        double debtUtil = input.CurrentDebtLimit > 0
            ? Math.Min(1.5, (double)(input.CurrentDebt / input.CurrentDebtLimit))
            : (input.CurrentDebt > 0 ? 1.0 : 0.0);

        // Logistic risk logit z = b + sum(w_i * x_i) -> P(risk) = 1 / (1 + e^-z)
        // Positive logit = higher risk; negative logit = lower risk
        double baseLogit = -0.6;
        double wOnTime = -2.4 * (onTimeRate - 0.5);       // onTimeRate=1 => -1.2; =0 => +1.2
        double wLate = 2.8 * lateFreq + 0.035 * Math.Min(90, input.AvgOverdueDays);
        double wReturn = 3.0 * returnRate;
        double wVolatility = 0.75 * Math.Min(1.5, cvOrder);
        double wUtil = 0.9 * Math.Max(0, debtUtil - 0.7);

        double logit = baseLogit + wOnTime + wLate + wReturn + wVolatility + wUtil;
        double riskProb = 1.0 / (1.0 + Math.Exp(-logit));
        int score = Math.Clamp((int)Math.Round((1.0 - riskProb) * 100.0), 5, 99);

        // Additive feature attribution in score-point space (approximate SHAP decomposition around baseline 65)
        const double baseline = 65.0;
        double scale = 18.0;
        double cOnTime = Math.Round(-wOnTime * scale, 1);
        double cLate = Math.Round(-wLate * scale, 1);
        double cReturn = Math.Round(-wReturn * scale, 1);
        double cVol = Math.Round(-wVolatility * scale, 1);
        double cUtil = Math.Round(-wUtil * scale, 1);

        var contributions = new List<FeatureContribution>
        {
            new("Tỷ lệ trả đúng hạn", $"{onTimeRate * 100:F1}% ({input.OnTimeInvoices}/{input.TotalInvoices} phiếu)", cOnTime),
            new("Tần suất & số ngày trễ", $"{input.OverdueInvoices} phiếu trễ (TB {input.AvgOverdueDays:F1} ngày)", cLate),
            new("Tỷ lệ hoàn trả hàng", $"{returnRate * 100:F1}% giá trị giao dịch", cReturn),
            new("Độ biến động đơn hàng (CV)", $"CV = {cvOrder:F2}", cVol),
            new("Áp lực sử dụng hạn mức", $"{debtUtil * 100:F0}% hạn mức", cUtil)
        };

        var (grade, riskLevel, multiplier) = score switch
        {
            >= 85 => ("A", "Low", 1.35m),
            >= 70 => ("B", "Medium", 1.05m),
            >= 50 => ("C", "High", 0.70m),
            _ => ("D", "Critical", 0.35m)
        };

        // Compute dynamic credit limit based on average order capacity & risk multiplier
        decimal capacityBase = Math.Max(meanOrder * 2.5m, input.TotalVolume / Math.Max(1, Math.Min(3, input.TotalInvoices)));
        if (input.CurrentDebtLimit > 0)
            capacityBase = (capacityBase + input.CurrentDebtLimit) / 2m;

        decimal rawSuggested = capacityBase * multiplier;
        // Round to nearest 1,000,000 VND (min 5,000,000 unless Critical with high overdue)
        decimal suggestedLimit = Math.Round(rawSuggested / 1_000_000m, MidpointRounding.AwayFromZero) * 1_000_000m;
        if (grade == "D" && input.OverdueInvoices >= 2)
            suggestedLimit = Math.Min(suggestedLimit, input.CurrentDebt); // Freeze at current exposure or lower
        else
            suggestedLimit = Math.Max(5_000_000m, suggestedLimit);

        string action;
        if (grade == "D" && input.OverdueInvoices > 0)
            action = "FREEZE";
        else if (input.CurrentDebtLimit <= 0)
            action = "INCREASE";
        else if (suggestedLimit >= input.CurrentDebtLimit * 1.15m)
            action = "INCREASE";
        else if (suggestedLimit <= input.CurrentDebtLimit * 0.85m)
            action = "DECREASE";
        else
            action = "KEEP";

        var reasons = new List<string>();
        if (onTimeRate >= 0.85)
            reasons.Add($"Thanh toán đúng hạn tốt ({onTimeRate * 100:F0}% số hóa đơn).");
        else if (onTimeRate < 0.6)
            reasons.Add($"Tỷ lệ thanh toán đúng hạn thấp ({onTimeRate * 100:F0}%).");

        if (input.OverdueInvoices > 0)
            reasons.Add($"Đang có {input.OverdueInvoices} phiếu quá hạn (trung bình {input.AvgOverdueDays:F0} ngày).");

        if (returnRate >= 0.10)
            reasons.Add($"Tỷ lệ hoàn trả hàng cao ({returnRate * 100:F1}% tổng giá trị), ảnh hưởng độ ổn định.");

        if (cvOrder >= 0.60)
            reasons.Add($"Giá trị đơn hàng biến động mạnh (CV = {cvOrder:F2}), cần theo dõi dòng tiền.");

        if (debtUtil >= 0.85)
            reasons.Add($"Dư nợ hiện tại đang chiếm {debtUtil * 100:F0}% hạn mức tín dụng.");

        if (reasons.Count == 0)
            reasons.Add("Lịch sử giao dịch và thanh toán ổn định, không có dấu hiệu rủi ro.");

        string actionText = action switch
        {
            "INCREASE" => $"Đề xuất TĂNG hạn mức lên {suggestedLimit:N0} VNĐ nhờ uy tín hạng {grade}.",
            "DECREASE" => $"Đề xuất GIẢM hạn mức xuống {suggestedLimit:N0} VNĐ để kiểm soát rủi ro.",
            "FREEZE" => $"CẢNH BÁO: Đề xuất ĐÓNG BĂNG / siết hạn mức còn {suggestedLimit:N0} VNĐ cho đến khi tất toán nợ quá hạn.",
            _ => $"Đề xuất GIỮ NGUYÊN hạn mức quanh mức {suggestedLimit:N0} VNĐ."
        };

        string summary = $"Điểm uy tín {score}/100 (Hạng {grade}, baseline {baseline:F0}). {actionText}";

        return new CreditScoreResult(
            input.PartnerId,
            input.PartnerType,
            input.Code,
            input.Name,
            input.CurrentDebt,
            input.CurrentDebtLimit,
            score,
            grade,
            riskLevel,
            Math.Round(onTimeRate * 100, 1),
            input.OverdueInvoices,
            Math.Round(input.AvgOverdueDays, 1),
            Math.Round(returnRate * 100, 1),
            Math.Round(cvOrder, 2),
            Math.Round(meanOrder, 0),
            suggestedLimit,
            action,
            summary,
            reasons,
            contributions
        );
    }

    private static (decimal Mean, double Cv) ComputeMeanAndCv(IReadOnlyList<decimal> values)
    {
        if (values.Count == 0) return (0m, 0.0);
        var mean = values.Average();
        if (values.Count == 1 || mean <= 0m) return (mean, 0.0);

        double dMean = (double)mean;
        double variance = values.Average(v => Math.Pow((double)v - dMean, 2));
        double stdDev = Math.Sqrt(variance);
        return (mean, stdDev / dMean);
    }
}
