using System.ComponentModel.DataAnnotations;

namespace WarehouseDebt.Api.DTOs;

public record LoginRequest([Required] string Username, [Required] string Password);

public record LoginResponse(string Token, UserDto User);

public record UserDto(int Id, string Username, string FullName, string? Email, string Role, bool IsActive, DateTime CreatedAt, bool MustChangePassword = false);

public record CreateUserRequest(
    [Required, MaxLength(50)] string Username,
    [Required, MinLength(6)] string Password,
    [Required, MaxLength(120)] string FullName,
    [MaxLength(120)] string? Email,
    [Required] string Role
);

public record UpdateUserRequest(
    [Required, MaxLength(120)] string FullName,
    [MaxLength(120)] string? Email,
    [Required] string Role,
    bool IsActive
);

public record ChangePasswordRequest(
    [Required] string CurrentPassword,
    [Required, MinLength(6)] string NewPassword
);

public record ResetPasswordRequest(
    [Required, MinLength(6)] string TemporaryPassword
);
