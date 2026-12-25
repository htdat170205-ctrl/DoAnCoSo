using System.ComponentModel.DataAnnotations;

namespace WarehouseDebt.Api.Models;

public static class VoucherDraftStatus
{
    public const string Pending = "Pending";
    public const string Confirmed = "Confirmed";
    public const string Rejected = "Rejected";
    public const string Withdrawn = "Withdrawn";
    public const string Cancelled = "Cancelled";
}

public class VoucherDraft
{
    public int Id { get; set; }
    [Required, MaxLength(40)] public string Code { get; set; } = string.Empty;
    [Required, MaxLength(10)] public string Kind { get; set; } = string.Empty;
    [Required, MaxLength(20)] public string Status { get; set; } = VoucherDraftStatus.Pending;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string Payload { get; set; } = string.Empty;
    public int? VoucherId { get; set; }
    [MaxLength(500)] public string? Reason { get; set; }
    public int? ProcessedByUserId { get; set; }
    public User? ProcessedByUser { get; set; }
    public DateTime? ProcessedAt { get; set; }
}
