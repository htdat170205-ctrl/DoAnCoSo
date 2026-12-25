using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WarehouseDebt.Api.Models;

public class Supplier
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(120)]
    public string? Email { get; set; }

    [MaxLength(300)]
    public string? Address { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal DebtLimit { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal CurrentDebt { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = [];

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Customer
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(120)]
    public string? Email { get; set; }

    [MaxLength(300)]
    public string? Address { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal DebtLimit { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal CurrentDebt { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = [];

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
