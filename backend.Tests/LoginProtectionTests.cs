using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WarehouseDebt.Api.Controllers;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Tests;

public class LoginProtectionTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly JwtService _jwt;
    private readonly FakeTimeProvider _clock;

    public LoginProtectionTests()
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
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero));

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
                Username = "user1",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Pass@123"),
                FullName = "User One",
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

    private static ClaimsPrincipal ParsePrincipalFromJwt(string token)
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        return new ClaimsPrincipal(new ClaimsIdentity(jwt.Claims, "Bearer"));
    }

    [Fact]
    public async Task Login_FiveConsecutiveFailures_LocksFor15Minutes_AndSuccessResetsCounter()
    {
        var auth = new AuthController(_db, _jwt, _clock);

        // 4 failures -> still Unauthorized, not locked
        for (int i = 0; i < 4; i++)
        {
            var res = await auth.Login(new LoginRequest("user1", "WrongPass"));
            Assert.IsType<UnauthorizedObjectResult>(res.Result);
        }

        var user = await _db.Users.FindAsync(2);
        Assert.Equal(4, user!.FailedLoginAttempts);
        Assert.Null(user.LockoutEndUtc);

        // Successful login resets counter
        var okRes = await auth.Login(new LoginRequest("user1", "Pass@123"));
        Assert.IsType<OkObjectResult>(okRes.Result);
        Assert.Equal(0, (await _db.Users.FindAsync(2))!.FailedLoginAttempts);

        // 5 consecutive failures lock for 15 minutes
        for (int i = 0; i < 4; i++)
        {
            var res = await auth.Login(new LoginRequest("user1", "WrongPass"));
            Assert.IsType<UnauthorizedObjectResult>(res.Result);
        }

        var lockRes = await auth.Login(new LoginRequest("user1", "WrongPass"));
        var lockedObj = Assert.IsType<ObjectResult>(lockRes.Result);
        Assert.Equal(StatusCodes.Status423Locked, lockedObj.StatusCode);

        user = await _db.Users.FindAsync(2);
        Assert.Equal(5, user!.FailedLoginAttempts);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime.AddMinutes(15), user.LockoutEndUtc);

        // Even correct password is blocked while lockout is active
        _clock.Advance(TimeSpan.FromMinutes(14));
        var stillLocked = await auth.Login(new LoginRequest("user1", "Pass@123"));
        var stillLockedObj = Assert.IsType<ObjectResult>(stillLocked.Result);
        Assert.Equal(StatusCodes.Status423Locked, stillLockedObj.StatusCode);

        // After 15 minutes, login succeeds and clears counter/lockout
        _clock.Advance(TimeSpan.FromMinutes(2));
        var unlockedRes = await auth.Login(new LoginRequest("user1", "Pass@123"));
        Assert.IsType<OkObjectResult>(unlockedRes.Result);

        user = await _db.Users.FindAsync(2);
        Assert.Equal(0, user!.FailedLoginAttempts);
        Assert.Null(user.LockoutEndUtc);
    }

    [Fact]
    public void LoginEndpoint_HasIpRateLimitingAttribute_AndPolicyLimitsPerIp()
    {
        var attr = typeof(AuthController).GetMethod(nameof(AuthController.Login))!
            .GetCustomAttributes(typeof(EnableRateLimitingAttribute), true)
            .Cast<EnableRateLimitingAttribute>()
            .FirstOrDefault();

        Assert.NotNull(attr);
        Assert.Equal(LoginRateLimitPolicy.PolicyName, attr!.PolicyName);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:Login:PermitLimit"] = "2",
                ["RateLimiting:Login:WindowSeconds"] = "60"
            })
            .Build();
        var options = new RateLimiterOptions();
        LoginRateLimitPolicy.Configure(options, config);
        Assert.Equal(StatusCodes.Status429TooManyRequests, options.RejectionStatusCode);

        var ip1Ctx = new DefaultHttpContext();
        ip1Ctx.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");
        var ip2Ctx = new DefaultHttpContext();
        ip2Ctx.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.2");

        var partition1 = LoginRateLimitPolicy.CreatePartition(ip1Ctx, permitLimit: 2, windowSeconds: 60);
        var partition2 = LoginRateLimitPolicy.CreatePartition(ip2Ctx, permitLimit: 2, windowSeconds: 60);

        Assert.Equal("10.0.0.1", partition1.PartitionKey);
        Assert.Equal("10.0.0.2", partition2.PartitionKey);

        using var limiter1 = partition1.Factory("10.0.0.1");
        using var limiter2 = partition2.Factory("10.0.0.2");

        Assert.True(limiter1.AttemptAcquire(1).IsAcquired);
        Assert.True(limiter1.AttemptAcquire(1).IsAcquired);
        Assert.False(limiter1.AttemptAcquire(1).IsAcquired); // 3rd request from IP1 blocked
        Assert.True(limiter2.AttemptAcquire(1).IsAcquired);  // IP2 unaffected
    }

    [Fact]
    public async Task SecurityStamp_RotatesAndInvalidatesToken_OnLockRoleChangePasswordChangeAndReset()
    {
        var auth = new AuthController(_db, _jwt, _clock);
        var usersCtrl = new UsersController(_db);
        AttachUser(usersCtrl, 1, UserRoles.Admin);

        async Task<ClaimsPrincipal> LoginAndGetPrincipal(string password)
        {
            var res = await auth.Login(new LoginRequest("user1", password));
            var ok = Assert.IsType<OkObjectResult>(res.Result);
            var payload = Assert.IsType<LoginResponse>(ok.Value);
            return ParsePrincipalFromJwt(payload.Token);
        }

        // 1. Fresh token is valid
        var principal1 = await LoginAndGetPrincipal("Pass@123");
        Assert.True((await TokenSecurityValidator.ValidateAsync(principal1, _db, _clock)).IsValid);

        // 2. Role change rotates stamp -> old token rejected
        var oldStamp = (await _db.Users.FindAsync(2))!.SecurityStamp;
        Assert.IsType<OkObjectResult>(await usersCtrl.Update(2, new UpdateUserRequest("User One", null, UserRoles.Accountant, true)));
        Assert.NotEqual(oldStamp, (await _db.Users.FindAsync(2))!.SecurityStamp);
        Assert.False((await TokenSecurityValidator.ValidateAsync(principal1, _db, _clock)).IsValid);

        // 3. Re-login gets valid token; locking account rotates stamp and fails status check
        var principal2 = await LoginAndGetPrincipal("Pass@123");
        Assert.True((await TokenSecurityValidator.ValidateAsync(principal2, _db, _clock)).IsValid);
        oldStamp = (await _db.Users.FindAsync(2))!.SecurityStamp;
        Assert.IsType<OkObjectResult>(await usersCtrl.Update(2, new UpdateUserRequest("User One", null, UserRoles.Accountant, false)));
        Assert.NotEqual(oldStamp, (await _db.Users.FindAsync(2))!.SecurityStamp);
        Assert.False((await TokenSecurityValidator.ValidateAsync(principal2, _db, _clock)).IsValid);

        // Unlock account for next checks
        Assert.IsType<OkObjectResult>(await usersCtrl.Update(2, new UpdateUserRequest("User One", null, UserRoles.Accountant, true)));

        // 4. Changing password rotates stamp -> old token rejected, returned new token accepted
        var principal3 = await LoginAndGetPrincipal("Pass@123");
        Assert.True((await TokenSecurityValidator.ValidateAsync(principal3, _db, _clock)).IsValid);
        AttachUser(auth, 2, UserRoles.Accountant);
        var changeRes = Assert.IsType<OkObjectResult>(await auth.ChangePassword(new ChangePasswordRequest("Pass@123", "NewPass@456")));
        Assert.False((await TokenSecurityValidator.ValidateAsync(principal3, _db, _clock)).IsValid);

        var newToken = JsonSerializer.SerializeToElement(changeRes.Value).GetProperty("token").GetString()!;
        var principal4 = ParsePrincipalFromJwt(newToken);
        Assert.True((await TokenSecurityValidator.ValidateAsync(principal4, _db, _clock)).IsValid);

        // 5. Admin reset password rotates stamp -> old token rejected
        oldStamp = (await _db.Users.FindAsync(2))!.SecurityStamp;
        Assert.IsType<OkObjectResult>(await usersCtrl.ResetPassword(2, new ResetPasswordRequest("Temp@789")));
        Assert.NotEqual(oldStamp, (await _db.Users.FindAsync(2))!.SecurityStamp);
        Assert.False((await TokenSecurityValidator.ValidateAsync(principal4, _db, _clock)).IsValid);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;
        public FakeTimeProvider(DateTimeOffset initial) => _utcNow = initial;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }
}
