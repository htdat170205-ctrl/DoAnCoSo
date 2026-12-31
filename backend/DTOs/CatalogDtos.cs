using System.ComponentModel.DataAnnotations;

namespace WarehouseDebt.Api.DTOs;

public record WarehouseRequest([Required, MaxLength(30)] string Code, [Required, MaxLength(150)] string Name, [MaxLength(300)] string? Address, bool IsActive = true);
public record CategoryRequest([Required, MaxLength(100)] string Name, [MaxLength(300)] string? Description, bool RequiresExpiryDate = false);
public record UnitRequest([Required, MaxLength(50)] string Name, [MaxLength(20)] string? Symbol);

public record ProductRequest(
    [Required, MaxLength(50)] string Sku,
    [Required, MaxLength(200)] string Name,
    int CategoryId,
    int UnitId,
    [Required, MaxLength(150)] string Specification,
    decimal MinStockLevel,
    bool IsActive = true
);

public record PartnerRequest(
    [Required, MaxLength(30)] string Code,
    [Required, MaxLength(200)] string Name,
    [MaxLength(30)] string? Phone,
    [MaxLength(120)] string? Email,
    [MaxLength(300)] string? Address,
    decimal DebtLimit
);
