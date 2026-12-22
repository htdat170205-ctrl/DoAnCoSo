using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = UserRoles.Admin)]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;

    public UsersController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<UserDto>>> GetAll()
    {
        var users = await _db.Users
            .OrderBy(u => u.Id)
            .Select(u => new UserDto(u.Id, u.Username, u.FullName, u.Email, u.Role, u.IsActive, u.CreatedAt))
            .ToListAsync();
        return Ok(users);
    }

    [HttpPost]
    public async Task<ActionResult<UserDto>> Create([FromBody] CreateUserRequest request)
    {
        if (await _db.Users.AnyAsync(u => u.Username == request.Username))
            return BadRequest(new { message = "Tên đăng nhập đã tồn tại." });

        if (request.Role is not (UserRoles.Admin or UserRoles.Warehouse or UserRoles.Accountant))
            return BadRequest(new { message = "Vai trò không hợp lệ." });

        var user = new User
        {
            Username = request.Username.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            FullName = request.FullName.Trim(),
            Email = request.Email?.Trim(),
            Role = request.Role,
            IsActive = true
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
        {
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "CREATE_USER",
                EntityType = "User",
                EntityId = user.Id.ToString(),
                Details = $"Tạo tài khoản {user.Username} (vai trò: {user.Role})",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });
            await _db.SaveChangesAsync();
        }

        return Ok(new UserDto(user.Id, user.Username, user.FullName, user.Email, user.Role, user.IsActive, user.CreatedAt));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateUserRequest request)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null) return NotFound();

        if (request.Role is not (UserRoles.Admin or UserRoles.Warehouse or UserRoles.Accountant))
            return BadRequest(new { message = "Vai trò không hợp lệ." });

        user.FullName = request.FullName.Trim();
        user.Email = request.Email?.Trim();
        user.Role = request.Role;
        user.IsActive = request.IsActive;

        if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
        {
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "UPDATE_USER",
                EntityType = "User",
                EntityId = user.Id.ToString(),
                Details = $"Cập nhật tài khoản {user.Username} (vai trò: {user.Role}, trạng thái: {(user.IsActive ? "Hoạt động" : "Khóa")})",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });
        }

        await _db.SaveChangesAsync();

        return Ok(new UserDto(user.Id, user.Username, user.FullName, user.Email, user.Role, user.IsActive, user.CreatedAt));
    }

    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs()
    {
        var logs = await _db.AuditLogs
            .Include(l => l.User)
            .OrderByDescending(l => l.CreatedAt)
            .Take(200)
            .Select(l => new
            {
                l.Id,
                l.Action,
                l.EntityType,
                l.EntityId,
                l.Details,
                l.IpAddress,
                l.CreatedAt,
                Username = l.User != null ? l.User.Username : "system",
                FullName = l.User != null ? l.User.FullName : "Hệ thống"
            })
            .ToListAsync();
        return Ok(logs);
    }
}
