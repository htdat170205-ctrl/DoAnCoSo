using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Services;

public static class VoucherDraftService
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opts.Converters.Add(new UtcDateTimeJsonConverter());
        opts.Converters.Add(new UtcNullableDateTimeJsonConverter());
        return opts;
    }

    public static async Task<VoucherDraft> CreateAsync<T>(AppDbContext db, string kind, int userId, T request)
    {
        var draft = new VoucherDraft
        {
            Code = $"{kind}-{Guid.NewGuid():N}"[..24].ToUpperInvariant(),
            Kind = kind,
            UserId = userId,
            Payload = JsonSerializer.Serialize(request, JsonOptions)
        };
        db.VoucherDrafts.Add(draft);
        await db.SaveChangesAsync();
        return draft;
    }

    public static async Task CancelReservationDraftsAsync(AppDbContext db, int reservationId, CancellationToken ct = default)
    {
        var drafts = await db.VoucherDrafts.Where(d => d.Kind == "PX" && d.Status == "Pending").ToListAsync(ct);
        foreach (var draft in drafts)
            if (Read<WarehouseDebt.Api.DTOs.CreateStockOutRequest>(draft).ReservationId == reservationId)
                draft.Status = "Cancelled";
    }

    public static T Read<T>(VoucherDraft draft) =>
        JsonSerializer.Deserialize<T>(draft.Payload, JsonOptions) ?? throw new InvalidOperationException("Phiếu không hợp lệ.");
}
