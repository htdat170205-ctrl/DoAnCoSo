using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WarehouseDebt.Api.Models;

public static class PaymentTargetTypes
{
    public const string Customer = "Customer";
    public const string Supplier = "Supplier";
}

public static class PaymentStatus
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
}

public class Payment
{
    public int Id { get; set; }

    [Required, MaxLength(40)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(20)]
    public string TargetType { get; set; } = PaymentTargetTypes.Customer;

    [Required, MaxLength(20)]
    public string Status { get; set; } = PaymentStatus.Approved;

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

    public DateTime PaymentDate { get; set; } = DateTime.UtcNow;

    [Required, MaxLength(30)]
    public string PaymentMethod { get; set; } = "Cash";

    [MaxLength(500)]
    public string? Note { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int? ApprovedByUserId { get; set; }
    public User? ApprovedByUser { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public int? RejectedByUserId { get; set; }
    public User? RejectedByUser { get; set; }
    public DateTime? RejectedAt { get; set; }

    [MaxLength(500)]
    public string? RejectionReason { get; set; }

    public int? CancelledByUserId { get; set; }
    public User? CancelledByUser { get; set; }
    public DateTime? CancelledAt { get; set; }

    [MaxLength(500)]
    public string? CancellationReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<PaymentAllocation> Allocations { get; set; } = new List<PaymentAllocation>();
}

public class PaymentAllocation
{
    public int Id { get; set; }
    public int PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;
    public int? StockOutId { get; set; }
    public StockOut? StockOut { get; set; }
    public int? StockInId { get; set; }
    public StockIn? StockIn { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }
}

public static class DebtLedgerEntryTypes
{
    public const string InvoiceOut = "INVOICE_OUT";
    public const string InvoiceIn = "INVOICE_IN";
    public const string PaymentReceipt = "PAYMENT_RECEIPT";
    public const string PaymentDisbursement = "PAYMENT_DISBURSEMENT";
    public const string PaymentReceiptReversal = "PAYMENT_RECEIPT_REVERSAL";
    public const string PaymentDisbursementReversal = "PAYMENT_DISBURSEMENT_REVERSAL";
    public const string CancelInvoice = "CANCEL_INVOICE";
    public const string SalesReturn = "SALES_RETURN";
    public const string PurchaseReturn = "PURCHASE_RETURN";
    public const string SalesRefund = "SALES_REFUND";
    public const string PurchaseRefund = "PURCHASE_REFUND";
}

/// <summary>
/// Sổ cái công nợ bất biến (append-only): mọi phát sinh tăng/giảm nợ đều ghi bút toán đối ứng.
/// </summary>
public class DebtLedgerEntry
{
    public int Id { get; set; }

    [Required, MaxLength(20)]
    public string TargetType { get; set; } = PaymentTargetTypes.Customer;

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public int? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }

    [Required, MaxLength(30)]
    public string EntryType { get; set; } = string.Empty;

    [Required, MaxLength(50)]
    public string ReferenceCode { get; set; } = string.Empty;

    public int? StockOutId { get; set; }
    public int? StockInId { get; set; }
    public int? PaymentId { get; set; }
    public int? StockReturnId { get; set; }
    public int? ReturnRefundId { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal DebitAmount { get; set; } // Ghi Nợ (tăng công nợ)

    [Column(TypeName = "decimal(18,2)")]
    public decimal CreditAmount { get; set; } // Ghi Có (giảm công nợ)

    [Column(TypeName = "decimal(18,2)")]
    public decimal BalanceAfter { get; set; }

    public DateTime EntryDate { get; set; } = DateTime.UtcNow;

    [MaxLength(400)]
    public string? Note { get; set; }

    public int CreatedByUserId { get; set; }
    public User CreatedByUser { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AccountingPeriod
{
    public int Id { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }

    [Required, MaxLength(10)]
    public string PeriodKey { get; set; } = string.Empty; // "YYYY-MM"

    public bool IsLocked { get; set; }
    public DateTime? LockedAt { get; set; }
    public int? LockedByUserId { get; set; }
    public User? LockedByUser { get; set; }

    [MaxLength(300)]
    public string? Note { get; set; }
}

public class AuditLog
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public User? User { get; set; }
    [Required, MaxLength(80)] public string Action { get; set; } = string.Empty;
    [Required, MaxLength(80)] public string EntityType { get; set; } = string.Empty;
    [MaxLength(80)] public string? EntityId { get; set; }
    [MaxLength(1000)] public string? Details { get; set; }
    [MaxLength(45)] public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
