using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Services;

public static class DebtLedgerService
{
    public static readonly TimeZoneInfo BusinessTimeZone = ResolveBusinessTimeZone();

    private static TimeZoneInfo ResolveBusinessTimeZone()
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" })
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var tz))
                return tz;
        }
        return TimeZoneInfo.CreateCustomTimeZone("ICT", TimeSpan.FromHours(7), "Indochina Time", "Indochina Time");
    }

    public static DateTime ToBusinessTime(DateTime date) => date.Kind switch
    {
        DateTimeKind.Utc => TimeZoneInfo.ConvertTimeFromUtc(date, BusinessTimeZone),
        DateTimeKind.Local => TimeZoneInfo.ConvertTimeFromUtc(date.ToUniversalTime(), BusinessTimeZone),
        _ => date
    };

    public static string GetPeriodKey(DateTime date)
    {
        var local = ToBusinessTime(date);
        return $"{local.Year:D4}-{local.Month:D2}";
    }

    public static async Task<string?> CheckPeriodLockedAsync(AppDbContext db, DateTime date)
    {
        var local = ToBusinessTime(date);
        var key = $"{local.Year:D4}-{local.Month:D2}";
        var period = await db.AccountingPeriods.FirstOrDefaultAsync(p => p.PeriodKey == key && p.IsLocked);
        if (period != null)
        {
            return $"Kỳ kế toán {local.Month:D2}/{local.Year} đã khóa, không thể tạo hoặc hủy chứng từ trong kỳ này.";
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
        int? stockReturnId = null,
        int? returnRefundId = null)
    {
        var newBalance = customer.CurrentDebt + debitAmount - creditAmount;
        if (newBalance < 0)
        {
            throw new InvalidOperationException(
                $"Số dư công nợ khách hàng '{customer.Code}' (ID {customer.Id}) bị âm ({newBalance:N2}) " +
                $"khi ghi bút toán {entryType} '{referenceCode}' (Nợ hiện tại: {customer.CurrentDebt:N2}, Phát sinh nợ: {debitAmount:N2}, Phát sinh có: {creditAmount:N2}).");
        }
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
            ReturnRefundId = returnRefundId,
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
        int? stockReturnId = null,
        int? returnRefundId = null)
    {
        var newBalance = supplier.CurrentDebt + debitAmount - creditAmount;
        if (newBalance < 0)
        {
            throw new InvalidOperationException(
                $"Số dư công nợ nhà cung cấp '{supplier.Code}' (ID {supplier.Id}) bị âm ({newBalance:N2}) " +
                $"khi ghi bút toán {entryType} '{referenceCode}' (Nợ hiện tại: {supplier.CurrentDebt:N2}, Phát sinh nợ: {debitAmount:N2}, Phát sinh có: {creditAmount:N2}).");
        }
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
            ReturnRefundId = returnRefundId,
            DebitAmount = debitAmount,
            CreditAmount = creditAmount,
            BalanceAfter = newBalance,
            EntryDate = entryDate,
            Note = note,
            CreatedByUserId = userId
        });
    }
}
