using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Data;

namespace WarehouseDebt.Api.Services;

public class MustChangePasswordMiddleware
{
    private readonly RequestDelegate _next;

    public MustChangePasswordMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, AppDbContext db)
    {
        if (context.User.Identity?.IsAuthenticated == true && !IsAllowedPath(context.Request.Path))
        {
            var idClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (int.TryParse(idClaim, out var userId))
            {
                var mustChange = await db.Users
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => (bool?)u.MustChangePassword)
                    .FirstOrDefaultAsync();

                if (mustChange == true)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/json; charset=utf-8";
                    await context.Response.WriteAsJsonAsync(new
                    {
                        message = "Bạn phải đổi mật khẩu trước khi tiếp tục sử dụng hệ thống.",
                        code = "MUST_CHANGE_PASSWORD"
                    });
                    return;
                }
            }
        }

        await _next(context);
    }

    private static bool IsAllowedPath(PathString path)
    {
        return path.Equals("/api/auth/change-password", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/api/auth/me", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase);
    }
}
