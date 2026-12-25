using System.ComponentModel.DataAnnotations;

namespace WarehouseDebt.Api.DTOs;

public record CreatePaymentRequest(
    [Required] string TargetType, // "Customer" | "Supplier"
    int? CustomerId,
    int? SupplierId,
    int? StockOutId,
    int? StockInId,
    [Range(0.01, double.MaxValue, ErrorMessage = "Số tiền thanh toán phải lớn hơn 0")] decimal Amount,
    DateTime? PaymentDate,
    [Required] string PaymentMethod, // "Cash" | "BankTransfer"
    string? Note
);

public record LockPeriodRequest(
    [Range(2000, 2100)] int Year,
    [Range(1, 12)] int Month,
    string? Note
);

public record ActionReasonRequest(
    [Required(ErrorMessage = "Vui lòng nhập lý do"), MaxLength(500)] string Reason
);
