using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WarehouseDebt.Api.Models;

public class Warehouse
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(300)]
    public string? Address { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<InventoryBatch> Batches { get; set; } = new List<InventoryBatch>();
}

public class Category
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(300)]
    public string? Description { get; set; }

    public bool RequiresExpiryDate { get; set; } = false;

    public ICollection<Product> Products { get; set; } = new List<Product>();
}

public class Unit
{
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Symbol { get; set; }

    public ICollection<Product> Products { get; set; } = new List<Product>();
}

/// <summary>
/// Danh mục sản phẩm: chỉ lưu mã, tên cụ thể, loại, đơn vị tính, quy cách.
/// Mã vạch, giá nhập, giá bán thuộc về Lô nhập kho (InventoryBatch).
/// </summary>
public class Product
{
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string Sku { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    public int UnitId { get; set; }
    public Unit Unit { get; set; } = null!;

    [Required, MaxLength(150)]
    public string Specification { get; set; } = string.Empty; // Quy cách: VD "Thùng 30 gói"

    [Column(TypeName = "decimal(18,2)")]
    public decimal MinStockLevel { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<InventoryBatch> Batches { get; set; } = new List<InventoryBatch>();
}

/// <summary>
/// Lô hàng tồn kho tại từng kho: lưu mã vạch, giá nhập, giá bán riêng theo từng lô nhập.
/// </summary>
public class InventoryBatch
{
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string BatchCode { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string Barcode { get; set; } = string.Empty;

    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    [Column(TypeName = "decimal(18,2)")]
    public decimal ImportPrice { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal SalePrice { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal InitialQuantity { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal RemainingQuantity { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal ReservedQuantity { get; set; } // Số lượng đang được dự giữ bởi đơn đặt hàng

    [NotMapped]
    public decimal AvailableQuantity => RemainingQuantity - ReservedQuantity;

    public DateTime ImportDate { get; set; } = DateTime.UtcNow;
    public DateTime? ManufactureDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
}
