using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Services;

public static class DebtLedgerService
{
    public static async Task<string?> CheckPeriodLockedAsync(AppDbContext db, DateTime date)
    {
        var key = $"{date.Year:D4}-{date.Month:D2}";
        var period = await db.AccountingPeriods.FirstOrDefaultAsync(p => p.PeriodKey == key && p.IsLocked);
        if (period != null)
        {
            return $"Kỳ kế toán {date.Month:D2}/{date.Year} đã khóa, không thể tạo hoặc hủy chứng từ trong kỳ này.";
        }
        return null;
    }

    public static void AppendCustomerEntry(
        AppDbContext db,
        Customer customer,
        string entryType,
        string referenceCode,
        decimal debitAmount,
        decimal creditAmount,
        DateTime entryDate,
        int userId,
        string? note = null,
        int? stockOutId = null,
        int? paymentId = null,
        int? stockReturnId = null)
    {
        var newBalance = Math.Max(0, customer.CurrentDebt + debitAmount - creditAmount);
        customer.CurrentDebt = newBalance;

        db.DebtLedgerEntries.Add(new DebtLedgerEntry
        {
            TargetType = PaymentTargetTypes.Customer,
            CustomerId = customer.Id,
            EntryType = entryType,
            ReferenceCode = referenceCode,
            StockOutId = stockOutId,
            PaymentId = paymentId,
            StockReturnId = stockReturnId,
            DebitAmount = debitAmount,
            CreditAmount = creditAmount,
            BalanceAfter = newBalance,
            EntryDate = entryDate,
            Note = note,
            CreatedByUserId = userId
        });
    }

    public static void AppendSupplierEntry(
        AppDbContext db,
        Supplier supplier,
        string entryType,
        string referenceCode,
        decimal debitAmount,
        decimal creditAmount,
        DateTime entryDate,
        int userId,
        string? note = null,
        int? stockInId = null,
        int? paymentId = null,
        int? stockReturnId = null)
    {
        var newBalance = Math.Max(0, supplier.CurrentDebt + debitAmount - creditAmount);
        supplier.CurrentDebt = newBalance;

        db.DebtLedgerEntries.Add(new DebtLedgerEntry
        {
            TargetType = PaymentTargetTypes.Supplier,
            SupplierId = supplier.Id,
            EntryType = entryType,
            ReferenceCode = referenceCode,
            StockInId = stockInId,
            PaymentId = paymentId,
            StockReturnId = stockReturnId,
            DebitAmount = debitAmount,
            CreditAmount = creditAmount,
            BalanceAfter = newBalance,
            EntryDate = entryDate,
            Note = note,
            CreatedByUserId = userId
        });
    }
}
