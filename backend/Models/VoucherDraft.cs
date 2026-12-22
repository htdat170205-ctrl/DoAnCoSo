using System.ComponentModel.DataAnnotations;

namespace WarehouseDebt.Api.Models;

public class VoucherDraft
{
    public int Id { get; set; }
    [Required, MaxLength(40)] public string Code { get; set; } = string.Empty;
    [Required, MaxLength(10)] public string Kind { get; set; } = string.Empty;
    [Required, MaxLength(20)] public string Status { get; set; } = "Pending";
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string Payload { get; set; } = string.Empty;
    public int? VoucherId { get; set; }
}
