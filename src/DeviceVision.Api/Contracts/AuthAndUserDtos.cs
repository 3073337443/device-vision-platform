using System.ComponentModel.DataAnnotations;
using DeviceVision.Api.Domain;

namespace DeviceVision.Api.Contracts;

public sealed class LoginRequest
{
    [Required(ErrorMessage = "用户名不能为空")]
    [StringLength(64)]
    public string UserName { get; set; } = string.Empty;

    [Required(ErrorMessage = "密码不能为空")]
    [StringLength(128, MinimumLength = 1)]
    public string Password { get; set; } = string.Empty;
}

public sealed record UserDto(
    int Id,
    string UserName,
    string DisplayName,
    UserRole Role,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime? LastLoginAtUtc);

public sealed record LoginResponse(string Token, DateTime ExpiresAtUtc, UserDto User);

public sealed class CreateUserRequest
{
    [Required]
    [StringLength(64, MinimumLength = 3)]
    [RegularExpression("^[A-Za-z0-9_.-]+$", ErrorMessage = "用户名只能包含字母、数字、下划线、点和短横线")]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [StringLength(64, MinimumLength = 1)]
    public string DisplayName { get; set; } = string.Empty;

    [Required]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "密码长度至少 8 位")]
    public string Password { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.Viewer;
}

public sealed class UpdateUserRequest
{
    [Required]
    [StringLength(64, MinimumLength = 1)]
    public string DisplayName { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.Viewer;

    public bool IsActive { get; set; } = true;

    [StringLength(128, MinimumLength = 8, ErrorMessage = "密码长度至少 8 位")]
    public string? NewPassword { get; set; }
}
