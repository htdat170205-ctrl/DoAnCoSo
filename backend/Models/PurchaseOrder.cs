using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WarehouseDebt.Api.Models;

public class ProductUnitConversion
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int UnitId { get; set; }
    public Unit Unit { get; set; } = null!;
    [Column(TypeName = "decimal(18,4)")] public decimal Factor { get; set; }
}

public static class PurchaseOrderStatus
{
    public const string Open = "Open";
    public const string Partial = "Partial";
    public const string Received = "Received";
    public const string Closed = "Closed";
    public const string Cancelled = "Cancelled";
}

public class PurchaseOrder
{
    public int Id { get; set; }
    [Required, MaxLength(40)] public string Code { get; set; } = string.Empty;
    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;
    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int Revision { get; set; }
    public DateTime OrderDate { get; set; } = DateTime.UtcNow;
    [Required, MaxLength(20)] public string Status { get; set; } = PurchaseOrderStatus.Open;
    [MaxLength(500)] public string? Note { get; set; }
    [MaxLength(500)] public string? StatusReason { get; set; }
    public int? StatusChangedByUserId { get; set; }
    public User? StatusChangedByUser { get; set; }
    public DateTime? StatusChangedAt { get; set; }
    public ICollection<PurchaseOrderLine> Lines { get; set; } = new List<PurchaseOrderLine>();
}

public class PurchaseOrderLine
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int UnitId { get; set; }
    public Unit Unit { get; set; } = null!;
    [Column(TypeName = "decimal(18,4)")] public decimal Factor { get; set; }
    [Column(TypeName = "decimal(18,4)")] public decimal Quantity { get; set; }
    [Column(TypeName = "decimal(18,4)")] public decimal ReceivedBaseQuantity { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal UnitPrice { get; set; }
}
