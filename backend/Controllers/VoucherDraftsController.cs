using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Api.Controllers;

public record OptionalReasonRequest(string? Reason);

[ApiController]
[Route("api/voucherdrafts")]
[Authorize]
public class VoucherDraftsController : ControllerBase
{
    private readonly AppDbContext _db;
    public VoucherDraftsController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetPending(
        [FromQuery] string kind,
        [FromQuery] string? status = null,
        [FromQuery] bool includeHistory = false)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var isAdmin = User.IsInRole(UserRoles.Admin);

        var query = _db.VoucherDrafts
            .Include(d => d.User)
            .Include(d => d.ProcessedByUser)
            .Where(d => d.Kind == kind)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(d => d.Status == status);
        }
        else if (includeHistory)
        {
            query = query.Where(d => d.Status != VoucherDraftStatus.Confirmed);
        }
        else
        {
            query = query.Where(d => d.Status == VoucherDraftStatus.Pending);
        }

        if (!isAdmin)
        {
            query = query.Where(d => d.Status == VoucherDraftStatus.Pending || d.UserId == userId);
        }

        var rows = await query
            .OrderByDescending(d => d.Status == VoucherDraftStatus.Pending)
            .ThenByDescending(d => d.CreatedAt)
            .ThenByDescending(d => d.Id)
            .Select(d => new
            {
                d.Id,
                d.Code,
                d.Status,
                d.CreatedAt,
                CreatedByUserId = d.UserId,
                CreatedBy = d.User.FullName,
                d.Reason,
                ProcessedBy = d.ProcessedByUser != null ? d.ProcessedByUser.FullName : null,
                d.ProcessedAt,
                d.Payload
            })
            .ToListAsync();

        var nowUtc = DateTime.UtcNow;
        var planByDraftId = new Dictionary<int, (CreateStockOutRequest Request, StockOutPlanResult Plan)>();
        var conflictMap = new Dictionary<int, string>();

        if (kind == "PX")
        {
            var allPendingPx = await _db.VoucherDrafts
                .Where(d => d.Kind == "PX" && d.Status == VoucherDraftStatus.Pending)
                .Select(d => new { d.Id, d.Code, d.Payload })
                .ToListAsync();

            var pendingPlans = new List<(int DraftId, string Code, CreateStockOutRequest Request, List<PlannedBatchAllocation> Allocations)>();
            foreach (var p in allPendingPx)
            {
                try
                {
                    var req = VoucherDraftService.Read<CreateStockOutRequest>(new VoucherDraft { Payload = p.Payload });
                    var plan = await StockOutAllocationService.PlanAsync(_db, req, nowUtc);
                    planByDraftId[p.Id] = (req, plan);
                    pendingPlans.Add((p.Id, p.Code, req, plan.Allocations));
                }
                catch
                {
                    // Ignore malformed draft payload during preview
                }
            }

            conflictMap = await StockOutAllocationService.DetectPendingConflictsAsync(_db, pendingPlans, nowUtc);
        }

        var result = new List<object>(rows.Count);
        foreach (var d in rows)
        {
            List<PlannedBatchAllocation>? plannedAllocations = null;
            string? allocationWarning = null;
            string? pendingConflictWarning = null;
            if (kind == "PX" && d.Status == VoucherDraftStatus.Pending)
            {
                if (planByDraftId.TryGetValue(d.Id, out var planned))
                {
                    plannedAllocations = planned.Plan.Allocations;
                    allocationWarning = planned.Plan.Warning;
                }
                else
                {
                    plannedAllocations = new List<PlannedBatchAllocation>();
                }
                conflictMap.TryGetValue(d.Id, out pendingConflictWarning);
            }

            result.Add(new
            {
                d.Id,
                d.Code,
                d.Status,
                d.CreatedAt,
                d.CreatedByUserId,
                d.CreatedBy,
                d.Reason,
                d.ProcessedBy,
                d.ProcessedAt,
                PlannedAllocations = plannedAllocations,
                AllocationWarning = allocationWarning,
                PendingConflictWarning = pendingConflictWarning,
                Request = JsonDocument.Parse(d.Payload).RootElement
            });
        }

        return Ok(result);
    }

    [HttpPost("{id:int}/reject")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Reject(int id, [FromBody] ActionReasonRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "Vui lòng nhập lý do từ chối phiếu chờ duyệt." });

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var reason = request.Reason.Trim();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var draft = await _db.VoucherDrafts.FindAsync(id);
            if (draft == null) return NotFound(new { message = "Phiếu chờ duyệt không tồn tại." });
            if (draft.Status != VoucherDraftStatus.Pending)
                return BadRequest(new { message = "Phiếu không còn chờ duyệt." });

            await ReleaseLinkedReservationAsync(draft);

            draft.Status = VoucherDraftStatus.Rejected;
            draft.Reason = reason;
            draft.ProcessedByUserId = userId;
            draft.ProcessedAt = DateTime.UtcNow;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "REJECT_VOUCHER_DRAFT",
                EntityType = "VoucherDraft",
                EntityId = draft.Code,
                Details = $"Từ chối phiếu chờ duyệt {draft.Code} ({draft.Kind}). Lý do: {reason}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { message = $"Đã từ chối phiếu {draft.Code}.", draft.Id, draft.Code, draft.Status, draft.Reason });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu đã được xử lý bởi giao dịch khác." });
        }
    }

    [HttpPost("{id:int}/withdraw")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Withdraw(int id, [FromBody] OptionalReasonRequest? request = null)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var reason = string.IsNullOrWhiteSpace(request?.Reason) ? "Người lập tự rút phiếu" : request!.Reason!.Trim();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var draft = await _db.VoucherDrafts.FindAsync(id);
            if (draft == null) return NotFound(new { message = "Phiếu chờ duyệt không tồn tại." });
            if (draft.Status != VoucherDraftStatus.Pending)
                return BadRequest(new { message = "Phiếu không còn chờ duyệt." });
            if (draft.UserId != userId)
                return StatusCode(403, new { message = "Chỉ người lập phiếu mới được tự rút phiếu của mình." });

            await ReleaseLinkedReservationAsync(draft);

            draft.Status = VoucherDraftStatus.Withdrawn;
            draft.Reason = reason;
            draft.ProcessedByUserId = userId;
            draft.ProcessedAt = DateTime.UtcNow;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "WITHDRAW_VOUCHER_DRAFT",
                EntityType = "VoucherDraft",
                EntityId = draft.Code,
                Details = $"Người lập tự rút phiếu chờ duyệt {draft.Code} ({draft.Kind}). Lý do: {reason}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { message = $"Đã rút phiếu {draft.Code}.", draft.Id, draft.Code, draft.Status, draft.Reason });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu đã được xử lý bởi giao dịch khác." });
        }
    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Cancel(int id, [FromBody] OptionalReasonRequest? request = null)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var reason = string.IsNullOrWhiteSpace(request?.Reason) ? "Quản trị viên hủy phiếu chờ duyệt" : request!.Reason!.Trim();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var draft = await _db.VoucherDrafts.FindAsync(id);
            if (draft == null) return NotFound();
            if (draft.Status != VoucherDraftStatus.Pending)
                return BadRequest(new { message = "Phiếu không còn chờ duyệt." });

            await ReleaseLinkedReservationAsync(draft);

            draft.Status = VoucherDraftStatus.Cancelled;
            draft.Reason = reason;
            draft.ProcessedByUserId = userId;
            draft.ProcessedAt = DateTime.UtcNow;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CANCEL_VOUCHER_DRAFT",
                EntityType = "VoucherDraft",
                EntityId = draft.Code,
                Details = $"Hủy phiếu chờ duyệt {draft.Code} ({draft.Kind}). Lý do: {reason}",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { message = "Đã hủy phiếu chờ duyệt." });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Phiếu đã được xử lý." });
        }
    }

    private async Task ReleaseLinkedReservationAsync(VoucherDraft draft)
    {
        if (draft.Kind == "PX")
        {
            var request = VoucherDraftService.Read<CreateStockOutRequest>(draft);
            if (request.ReservationId.HasValue)
            {
                var reservation = await _db.StockReservations.FindAsync(request.ReservationId.Value);
                if (reservation?.Status == ReservationStatus.AwaitingApproval)
                    reservation.Status = ReservationStatus.Pending;
            }
        }
    }
}
