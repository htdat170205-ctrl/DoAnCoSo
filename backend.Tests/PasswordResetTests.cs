using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WarehouseDebt.Api.Controllers;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Tests;

public class PasswordResetTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly JwtService _jwt;

    public PasswordResetTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "test-secret-key-at-least-32-bytes-long-12345!",
                ["Jwt:Issuer"] = "WarehouseDebtApi",
                ["Jwt:Audience"] = "WarehouseDebtClient",
                ["Jwt:ExpireMinutes"] = "60"
            })
            .Build();
        _jwt = new JwtService(config);

        _db.Users.AddRange(
            new User
            {
                Username = "admin",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"),
                FullName = "Admin",
                Role = UserRoles.Admin,
                IsActive = true
            },
            new User
            {
                Username = "staff",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("OldPass@123"),
                FullName = "Staff User",
                Role = UserRoles.Warehouse,
                IsActive = true
            }
        );
        _db.SaveChanges();
    }

    private static void AttachUser(ControllerBase controller, int userId, string role)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Role, role)
        };
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"))
            }
        };
    }

    [Fact]
    public void ResetPassword_IsRestrictedToAdminRole()
    {
        var classAttr = typeof(UsersController).GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().FirstOrDefault();
        var methodAttr = typeof(UsersController).GetMethod(nameof(UsersController.ResetPassword))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().FirstOrDefault();

        Assert.NotNull(classAttr);
        Assert.Equal(UserRoles.Admin, classAttr!.Roles);
        Assert.NotNull(methodAttr);
        Assert.Equal(UserRoles.Admin, methodAttr!.Roles);
    }

    [Fact]
    public async Task ResetPassword_HashesWithBCrypt_SetsMustChangePassword_AndValidatesLength()
    {
        var usersCtrl = new UsersController(_db);
        AttachUser(usersCtrl, 1, UserRoles.Admin);

        var shortRes = await usersCtrl.ResetPassword(2, new ResetPasswordRequest("12345"));
        Assert.IsType<BadRequestObjectResult>(shortRes);

        var okRes = await usersCtrl.ResetPassword(2, new ResetPasswordRequest("Temp@123"));
        Assert.IsType<OkObjectResult>(okRes);

        var staff = await _db.Users.FindAsync(2);
        Assert.NotNull(staff);
        Assert.True(staff!.MustChangePassword);
        Assert.True(BCrypt.Net.BCrypt.Verify("Temp@123", staff.PasswordHash));
        Assert.False(BCrypt.Net.BCrypt.Verify("OldPass@123", staff.PasswordHash));

        var audit = await _db.AuditLogs.SingleAsync(a => a.Action == "RESET_PASSWORD");
        Assert.Equal("2", audit.EntityId);
    }

    [Fact]
    public async Task MustChangePassword_BlocksApiUntilPasswordChanged()
    {
        var usersCtrl = new UsersController(_db);
        AttachUser(usersCtrl, 1, UserRoles.Admin);
        Assert.IsType<OkObjectResult>(await usersCtrl.ResetPassword(2, new ResetPasswordRequest("Temp@123")));

        var authCtrl = new AuthController(_db, _jwt);
        AttachUser(authCtrl, 2, UserRoles.Warehouse);

        // Login with temporary password succeeds and flags MustChangePassword
        var loginRes = await authCtrl.Login(new LoginRequest("staff", "Temp@123"));
        var loginOk = Assert.IsType<OkObjectResult>(loginRes.Result);
        var loginPayload = Assert.IsType<LoginResponse>(loginOk.Value);
        Assert.True(loginPayload.User.MustChangePassword);

        // Middleware blocks normal API routes
        var nextCalled = false;
        var middleware = new MustChangePasswordMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        var blockedCtx = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, "2"), new Claim(ClaimTypes.Role, UserRoles.Warehouse) },
                "Bearer"))
        };
        blockedCtx.Request.Path = "/api/products";
        blockedCtx.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(blockedCtx, _db);
        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, blockedCtx.Response.StatusCode);
        blockedCtx.Response.Body.Position = 0;
        var errorBody = await JsonSerializer.DeserializeAsync<JsonElement>(blockedCtx.Response.Body);
        Assert.Equal("MUST_CHANGE_PASSWORD", errorBody.GetProperty("code").GetString());

        // Middleware allows /api/auth/change-password
        var changePwdCtx = new DefaultHttpContext
        {
            User = blockedCtx.User
        };
        changePwdCtx.Request.Path = "/api/auth/change-password";
        await middleware.InvokeAsync(changePwdCtx, _db);
        Assert.True(nextCalled);

        // Changing password to the same temporary password is rejected
        var sameRes = await authCtrl.ChangePassword(new ChangePasswordRequest("Temp@123", "Temp@123"));
        Assert.IsType<BadRequestObjectResult>(sameRes);

        // Changing password to a new valid password clears MustChangePassword
        var changedRes = await authCtrl.ChangePassword(new ChangePasswordRequest("Temp@123", "NewPass@456"));
        var changedOk = Assert.IsType<OkObjectResult>(changedRes);
        var changedJson = JsonSerializer.SerializeToElement(changedOk.Value);
        Assert.False(changedJson.GetProperty("user").GetProperty("MustChangePassword").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(changedJson.GetProperty("token").GetString()));

        // Middleware now allows /api/products
        nextCalled = false;
        var allowedCtx = new DefaultHttpContext { User = blockedCtx.User };
        allowedCtx.Request.Path = "/api/products";
        await middleware.InvokeAsync(allowedCtx, _db);
        Assert.True(nextCalled);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
