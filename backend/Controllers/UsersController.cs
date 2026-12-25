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
            .Select(u => new UserDto(u.Id, u.Username, u.FullName, u.Email, u.Role, u.IsActive, u.CreatedAt, u.MustChangePassword))
            .ToListAsync();
        return Ok(users);
    }

    [HttpPost]
    public async Task<ActionResult<UserDto>> Create([FromBody] CreateUserRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
            return BadRequest(new { message = "Mật khẩu phải có ít nhất 6 ký tự." });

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

        return Ok(new UserDto(user.Id, user.Username, user.FullName, user.Email, user.Role, user.IsActive, user.CreatedAt, user.MustChangePassword));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateUserRequest request)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null) return NotFound();

        if (request.Role is not (UserRoles.Admin or UserRoles.Warehouse or UserRoles.Accountant))
            return BadRequest(new { message = "Vai trò không hợp lệ." });

        var roleChanged = !string.Equals(user.Role, request.Role, StringComparison.Ordinal);
        var accountLocked = user.IsActive && !request.IsActive;
        var accountUnlocked = !user.IsActive && request.IsActive;

        user.FullName = request.FullName.Trim();
        user.Email = request.Email?.Trim();
        user.Role = request.Role;
        user.IsActive = request.IsActive;

        if (roleChanged || accountLocked)
        {
            user.RotateSecurityStamp();
        }

        if (accountUnlocked)
        {
            user.FailedLoginAttempts = 0;
            user.LockoutEndUtc = null;
        }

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

        return Ok(new UserDto(user.Id, user.Username, user.FullName, user.Email, user.Role, user.IsActive, user.CreatedAt, user.MustChangePassword));
    }

    [HttpPost("{id:int}/reset-password")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> ResetPassword(int id, [FromBody] ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.TemporaryPassword) || request.TemporaryPassword.Length < 6)
            return BadRequest(new { message = "Mật khẩu tạm phải có ít nhất 6 ký tự." });

        var user = await _db.Users.FindAsync(id);
        if (user == null) return NotFound(new { message = "Tài khoản không tồn tại." });

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.TemporaryPassword);
        user.MustChangePassword = true;
        user.FailedLoginAttempts = 0;
        user.LockoutEndUtc = null;
        user.RotateSecurityStamp();

        if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
        {
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = "RESET_PASSWORD",
                EntityType = "User",
                EntityId = user.Id.ToString(),
                Details = $"Đặt lại mật khẩu tạm cho tài khoản {user.Username}",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });
        }

        await _db.SaveChangesAsync();
        return Ok(new { message = $"Đã đặt lại mật khẩu tạm cho tài khoản {user.Username}. Người dùng phải đổi mật khẩu ở lần đăng nhập kế tiếp." });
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
