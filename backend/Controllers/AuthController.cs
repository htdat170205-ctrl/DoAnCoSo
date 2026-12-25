using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    public const int MaxFailedLoginAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private readonly AppDbContext _db;
    private readonly JwtService _jwt;
    private readonly TimeProvider _timeProvider;

    public AuthController(AppDbContext db, JwtService jwt, TimeProvider? timeProvider = null)
    {
        _db = db;
        _jwt = jwt;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    [HttpPost("login")]
    [EnableRateLimiting(LoginRateLimitPolicy.PolicyName)]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == request.Username);
        if (user == null)
        {
            return Unauthorized(new { message = "Tên đăng nhập hoặc mật khẩu không đúng." });
        }

        if (!user.IsActive)
        {
            return Unauthorized(new { message = "Tài khoản đã bị khóa hoặc ngừng hoạt động." });
        }

        if (user.LockoutEndUtc.HasValue && user.LockoutEndUtc.Value > now)
        {
            var remainingMinutes = Math.Max(1, (int)Math.Ceiling((user.LockoutEndUtc.Value - now).TotalMinutes));
            return StatusCode(StatusCodes.Status423Locked, new
            {
                message = $"Tài khoản tạm thời bị khóa do đăng nhập sai nhiều lần. Vui lòng thử lại sau {remainingMinutes} phút.",
                lockoutEndUtc = user.LockoutEndUtc.Value
            });
        }

        if (user.LockoutEndUtc.HasValue && user.LockoutEndUtc.Value <= now)
        {
            user.FailedLoginAttempts = 0;
            user.LockoutEndUtc = null;
        }

        if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= MaxFailedLoginAttempts)
            {
                user.LockoutEndUtc = now.Add(LockoutDuration);
                user.RotateSecurityStamp();
                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = user.Id,
                    Action = "LOGIN_LOCKOUT",
                    EntityType = "User",
                    EntityId = user.Id.ToString(),
                    Details = $"Tài khoản {user.Username} bị tạm khóa 15 phút sau {MaxFailedLoginAttempts} lần đăng nhập sai liên tiếp",
                    IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
                });
                await _db.SaveChangesAsync();
                return StatusCode(StatusCodes.Status423Locked, new
                {
                    message = $"Đăng nhập sai {MaxFailedLoginAttempts} lần liên tiếp. Tài khoản bị khóa tạm thời trong 15 phút.",
                    lockoutEndUtc = user.LockoutEndUtc.Value
                });
            }

            await _db.SaveChangesAsync();
            return Unauthorized(new { message = "Tên đăng nhập hoặc mật khẩu không đúng." });
        }

        var needsSave = false;
        if (user.FailedLoginAttempts > 0 || user.LockoutEndUtc.HasValue)
        {
            user.FailedLoginAttempts = 0;
            user.LockoutEndUtc = null;
            needsSave = true;
        }

        if (string.IsNullOrWhiteSpace(user.SecurityStamp))
        {
            user.RotateSecurityStamp();
            needsSave = true;
        }

        if (needsSave)
        {
            await _db.SaveChangesAsync();
        }

        var token = _jwt.GenerateToken(user);
        return Ok(new LoginResponse(token, ToDto(user)));
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me()
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return NotFound();
        return Ok(ToDto(user));
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 6)
        {
            return BadRequest(new { message = "Mật khẩu mới phải có ít nhất 6 ký tự." });
        }

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return NotFound();

        if (!BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
        {
            return BadRequest(new { message = "Mật khẩu hiện tại không chính xác." });
        }

        if (user.MustChangePassword && BCrypt.Net.BCrypt.Verify(request.NewPassword, user.PasswordHash))
        {
            return BadRequest(new { message = "Mật khẩu mới phải khác mật khẩu tạm hiện tại." });
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        user.MustChangePassword = false;
        user.FailedLoginAttempts = 0;
        user.LockoutEndUtc = null;
        user.RotateSecurityStamp();
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Action = "CHANGE_PASSWORD",
            EntityType = "User",
            EntityId = user.Id.ToString(),
            Details = $"Tài khoản {user.Username} đổi mật khẩu",
            IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString()
        });
        await _db.SaveChangesAsync();

        var token = _jwt.GenerateToken(user);
        return Ok(new { message = "Đổi mật khẩu thành công.", token, user = ToDto(user) });
    }

    private static UserDto ToDto(User user) =>
        new(user.Id, user.Username, user.FullName, user.Email, user.Role, user.IsActive, user.CreatedAt, user.MustChangePassword);
}
