using System.ComponentModel.DataAnnotations;

namespace WarehouseDebt.Api.Models;

public static class UserRoles
{
    public const string Admin = "Admin";
    public const string Warehouse = "Warehouse";
    public const string Accountant = "Accountant";
}

public class User
{
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string PasswordHash { get; set; } = string.Empty;

    [Required, MaxLength(120)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(120)]
    public string? Email { get; set; }

    [Required, MaxLength(30)]
    public string Role { get; set; } = UserRoles.Warehouse;

    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public int FailedLoginAttempts { get; set; }
    public DateTime? LockoutEndUtc { get; set; }

    [Required, MaxLength(64)]
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public void RotateSecurityStamp()
    {
        SecurityStamp = Guid.NewGuid().ToString("N");
    }
}
