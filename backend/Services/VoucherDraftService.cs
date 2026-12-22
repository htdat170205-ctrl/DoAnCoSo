using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Services;

public static class VoucherDraftService
{
    public static async Task<VoucherDraft> CreateAsync<T>(AppDbContext db, string kind, int userId, T request)
    {
        var draft = new VoucherDraft
        {
            Code = $"{kind}-{Guid.NewGuid():N}"[..24].ToUpperInvariant(),
            Kind = kind,
            UserId = userId,
            Payload = JsonSerializer.Serialize(request, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        };
        db.VoucherDrafts.Add(draft);
        await db.SaveChangesAsync();
        return draft;
    }

    public static T Read<T>(VoucherDraft draft) =>
        JsonSerializer.Deserialize<T>(draft.Payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidOperationException("Phiếu không hợp lệ.");
}
