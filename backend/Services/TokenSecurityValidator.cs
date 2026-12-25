using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;

namespace WarehouseDebt.Api.Services;

public static class TokenSecurityValidator
{
    public static async Task<(bool IsValid, string? FailureReason)> ValidateAsync(
        ClaimsPrincipal? principal,
        AppDbContext db,
        TimeProvider? timeProvider = null,
        CancellationToken ct = default)
    {
        if (principal?.Identity?.IsAuthenticated != true)
            return (false, "Token không hợp lệ.");

        var idClaim = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var tokenStamp = principal.FindFirstValue(JwtService.SecurityStampClaimType);
        if (!int.TryParse(idClaim, out var userId) || string.IsNullOrWhiteSpace(tokenStamp))
            return (false, "Token thiếu thông tin xác thực bảo mật.");

        var user = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.IsActive,
                u.SecurityStamp,
                u.Role,
                u.LockoutEndUtc
            })
            .FirstOrDefaultAsync(ct);

        if (user == null)
            return (false, "Tài khoản không tồn tại.");

        if (!user.IsActive)
            return (false, "Tài khoản đã bị khóa.");

        var now = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        if (user.LockoutEndUtc.HasValue && user.LockoutEndUtc.Value > now)
            return (false, "Tài khoản đang bị tạm khóa.");

        if (string.IsNullOrWhiteSpace(user.SecurityStamp) ||
            !string.Equals(user.SecurityStamp, tokenStamp, StringComparison.Ordinal))
            return (false, "Phiên đăng nhập đã bị thu hồi. Vui lòng đăng nhập lại.");

        var roleClaim = principal.FindFirstValue(ClaimTypes.Role);
        if (!string.Equals(user.Role, roleClaim, StringComparison.Ordinal))
            return (false, "Quyền tài khoản đã thay đổi. Vui lòng đăng nhập lại.");

        return (true, null);
    }
}

public static class LoginRateLimitPolicy
{
    public const string PolicyName = "login";
    public const int DefaultPermitLimit = 10;
    public const int DefaultWindowSeconds = 60;

    public static RateLimitPartition<string> CreatePartition(HttpContext httpContext, int permitLimit, int windowSeconds)
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromSeconds(windowSeconds),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0,
            AutoReplenishment = true
        });
    }

    public static void Configure(RateLimiterOptions options, IConfiguration configuration)
    {
        var permitLimit = int.TryParse(configuration["RateLimiting:Login:PermitLimit"], out var parsedLimit) && parsedLimit > 0
            ? parsedLimit
            : DefaultPermitLimit;
        var windowSeconds = int.TryParse(configuration["RateLimiting:Login:WindowSeconds"], out var parsedWindow) && parsedWindow > 0
            ? parsedWindow
            : DefaultWindowSeconds;

        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, ct) =>
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
            }
            await context.HttpContext.Response.WriteAsJsonAsync(new
            {
                message = "Quá nhiều yêu cầu đăng nhập từ địa chỉ IP này. Vui lòng thử lại sau ít phút."
            }, ct);
        };

        options.AddPolicy(PolicyName, httpContext => CreatePartition(httpContext, permitLimit, windowSeconds));
    }
}
