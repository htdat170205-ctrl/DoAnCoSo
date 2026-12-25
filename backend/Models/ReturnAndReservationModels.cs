using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WarehouseDebt.Api.Models;

public static class ReturnTypes
{
    public const string SalesReturn = "SalesReturn";       // Khách trả hàng
    public const string PurchaseReturn = "PurchaseReturn"; // Trả hàng NCC
}

public static class RefundStatus
{
    public const string None = "None";
    public const string Pending = "Pending";
    public const string Refunded = "Refunded";
}

public class StockReturn
{
    public int Id { get; set; }

    [Required, MaxLength(40)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(20)]
    public string ReturnType { get; set; } = ReturnTypes.SalesReturn;

    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public int? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }

    public int? StockOutId { get; set; }
    public StockOut? StockOut { get; set; }

    public int? StockInId { get; set; }
    public StockIn? StockIn { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public DateTime ReturnDate { get; set; } = DateTime.UtcNow;

    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalAmount { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal DebtReductionAmount { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal RefundAmount { get; set; }

    [Required, MaxLength(20)]
    public string RefundStatus { get; set; } = Models.RefundStatus.None;

    [MaxLength(500)]
    public string? Reason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ReturnRefund? Refund { get; set; }

    public ICollection<StockReturnDetail> Details { get; set; } = new List<StockReturnDetail>();
}

public class ReturnRefund
{
    public int Id { get; set; }

    [Required, MaxLength(40)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(20)]
    public string TargetType { get; set; } = PaymentTargetTypes.Customer;

    public int StockReturnId { get; set; }
    public StockReturn StockReturn { get; set; } = null!;

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public int? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }

    public int? StockOutId { get; set; }
    public StockOut? StockOut { get; set; }

    public int? StockInId { get; set; }
    public StockIn? StockIn { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    public DateTime RefundDate { get; set; } = DateTime.UtcNow;

    [Required, MaxLength(30)]
    public string PaymentMethod { get; set; } = "Cash";

    [MaxLength(500)]
    public string? Note { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class StockReturnDetail
{
    public int Id { get; set; }
    public int StockReturnId { get; set; }
    public StockReturn StockReturn { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int InventoryBatchId { get; set; }
    public InventoryBatch InventoryBatch { get; set; } = null!;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Quantity { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal UnitPrice { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalPrice { get; set; }
}

public static class ReservationStatus
{
    public const string Pending = "Pending";
    public const string AwaitingApproval = "AwaitingApproval";
    public const string Expired = "Expired";
    public const string Fulfilled = "Fulfilled";
    public const string Cancelled = "Cancelled";
}

public class StockReservation
{
    public int Id { get; set; }

    [Required, MaxLength(40)]
    public string Code { get; set; } = string.Empty;

    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public DateTime ReservationDate { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAt { get; set; }

    [Required, MaxLength(20)]
    public string Status { get; set; } = ReservationStatus.Pending;

    public int? FulfilledStockOutId { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<StockReservationDetail> Details { get; set; } = new List<StockReservationDetail>();
}

public class StockReservationDetail
{
    public int Id { get; set; }
    public int StockReservationId { get; set; }
    public StockReservation StockReservation { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int InventoryBatchId { get; set; }
    public InventoryBatch InventoryBatch { get; set; } = null!;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Quantity { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal UnitPrice { get; set; }
}
