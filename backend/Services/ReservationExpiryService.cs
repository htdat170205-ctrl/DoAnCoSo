using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Services;

public static class ReservationExpiry
{
    public static async Task ExpireAsync(AppDbContext db, DateTime now, CancellationToken ct = default)
    {
        var ids = await db.StockReservations.Where(r =>
            (r.Status == ReservationStatus.Pending || r.Status == ReservationStatus.AwaitingApproval)
            && r.ExpiresAt.HasValue && r.ExpiresAt.Value <= now).Select(r => r.Id).ToListAsync(ct);
        foreach (var id in ids)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var r = await db.StockReservations.Include(x => x.Details).ThenInclude(d => d.InventoryBatch)
                    .FirstOrDefaultAsync(x => x.Id == id, ct);
                if (r == null || r.Status is not (ReservationStatus.Pending or ReservationStatus.AwaitingApproval)
                    || r.ExpiresAt > now) continue;
                foreach (var group in r.Details.GroupBy(d => d.InventoryBatchId))
                    group.First().InventoryBatch.ReservedQuantity -= group.Sum(d => d.Quantity);
                r.Status = ReservationStatus.Expired;
                await VoucherDraftService.CancelReservationDraftsAsync(db, r.Id, ct);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                await tx.RollbackAsync(ct);
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }
    }
}

public class ReservationExpiryWorker(IServiceScopeFactory scopes, ILogger<ReservationExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await ReservationExpiry.ExpireAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), DateTime.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "Không thể cập nhật đơn giữ chỗ hết hạn."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
