using WarehouseDebt.Api.Services;
using WarehouseDebt.Api.DTOs;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/voucherdrafts")]
[Authorize]
public class VoucherDraftsController : ControllerBase
{
    private readonly AppDbContext _db;
    public VoucherDraftsController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetPending([FromQuery] string kind)
    {
        var rows = await _db.VoucherDrafts.Where(d => d.Kind == kind && d.Status == "Pending")
            .OrderByDescending(d => d.CreatedAt)
            .Select(d => new { d.Id, d.Code, d.Status, d.CreatedAt, CreatedBy = d.User.FullName, d.Payload })
            .ToListAsync();
        return Ok(rows.Select(d => new { d.Id, d.Code, d.Status, d.CreatedAt, d.CreatedBy,
            Request = JsonDocument.Parse(d.Payload).RootElement }));

    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Cancel(int id)
    {
        var draft = await _db.VoucherDrafts.FindAsync(id);
        if (draft == null) return NotFound();
        if (draft.Status != "Pending") return BadRequest(new { message = "Phiếu không còn chờ duyệt." });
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
        draft.Status = "Cancelled";
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "Phiếu đã được xử lý." }); }
        return Ok(new { message = "Đã hủy phiếu chờ duyệt." });
    }
}
