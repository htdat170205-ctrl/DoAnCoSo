using System.ComponentModel.DataAnnotations;

namespace WarehouseDebt.Api.DTOs;

public record ReturnItemRequest(
    int InventoryBatchId,
    [Range(0.01, double.MaxValue, ErrorMessage = "Số lượng trả phải lớn hơn 0")] decimal Quantity,
    [Range(0, double.MaxValue)] decimal UnitPrice
);

public record CreateSalesReturnRequest(
    int StockOutId,
    string? Reason,
    [MinLength(1)] List<ReturnItemRequest> Details
);

public record CreatePurchaseReturnRequest(
    int StockInId,
    string? Reason,
    [MinLength(1)] List<ReturnItemRequest> Details
);

public record ReservationItemRequest(
    int InventoryBatchId,
    [Range(0.01, double.MaxValue, ErrorMessage = "Số lượng giữ chỗ phải lớn hơn 0")] decimal Quantity,
    [Range(0, double.MaxValue)] decimal? UnitPrice
);

public record CreateReservationRequest(
    int WarehouseId,
    int CustomerId,
    DateTime? ExpiresAt,
    string? Note,
    [MinLength(1)] List<ReservationItemRequest> Details
);
