using System.ComponentModel.DataAnnotations;

namespace WarehouseDebt.Api.DTOs;

public record StockInItemRequest(
    int ProductId,
    [Required, MaxLength(80)] string Barcode,
    [Range(0.01, double.MaxValue, ErrorMessage = "Số lượng phải lớn hơn 0")] decimal Quantity,
    [Range(0, double.MaxValue, ErrorMessage = "Giá nhập không hợp lệ")] decimal ImportPrice,
    [Range(0, double.MaxValue, ErrorMessage = "Giá bán không hợp lệ")] decimal SalePrice,
    DateTime? ExpiryDate,
    DateTime? ManufactureDate = null
);

public record CreateStockInRequest(
    int WarehouseId,
    int SupplierId,
    DateTime? ImportDate,
    [Range(0, double.MaxValue)] decimal PaidAmount,
    DateTime? DueDate,
    string? Note,
    [MinLength(1, ErrorMessage = "Phải có ít nhất 1 sản phẩm")] List<StockInItemRequest> Details,
    int? PurchaseOrderId = null
);

public record StockOutItemRequest(
    int? InventoryBatchId, // Required in MANUAL mode
    int? ProductId,        // Required in FIFO / FEFO mode
    [Range(0.01, double.MaxValue, ErrorMessage = "Số lượng phải lớn hơn 0")] decimal Quantity,
    [Range(0, double.MaxValue)] decimal? UnitPrice
);

public record CreateStockOutRequest(
    int WarehouseId,
    int CustomerId,
    DateTime? ExportDate,
    [Range(0, double.MaxValue)] decimal PaidAmount,
    DateTime? DueDate,
    string? Note,
    string ExportMode = "MANUAL", // MANUAL | FIFO | FEFO
    [MinLength(1, ErrorMessage = "Phải có ít nhất 1 dòng hàng xuất")] List<StockOutItemRequest> Details = null!,
    int? ReservationId = null
);

public record StockTransferItemRequest(
    int InventoryBatchId,
    [Range(0.01, double.MaxValue, ErrorMessage = "Số lượng chuyển phải lớn hơn 0")] decimal Quantity
);

public record CreateStockTransferRequest(
    int SourceWarehouseId,
    int DestinationWarehouseId,
    [property: System.Text.Json.Serialization.JsonIgnore] DateTime? TransferDate,
    string? Note,
    [MinLength(1, ErrorMessage = "Phải có ít nhất 1 lô hàng chuyển")] List<StockTransferItemRequest> Details
);

public record AdjustmentItemRequest(
    int InventoryBatchId,
    [Range(0, double.MaxValue, ErrorMessage = "Số lượng thực tế không được âm")] decimal ActualQuantity
);

public record CreateStockAdjustmentRequest(
    int WarehouseId,
    [property: System.Text.Json.Serialization.JsonIgnore] DateTime? AdjustmentDate,
    string? Reason,
    [MinLength(1, ErrorMessage = "Phải có ít nhất 1 lô hàng kiểm kê")] List<AdjustmentItemRequest> Details
);
