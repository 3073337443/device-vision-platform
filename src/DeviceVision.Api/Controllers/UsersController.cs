using DeviceVision.Api.Auth;
using DeviceVision.Api.Common;
using DeviceVision.Api.Contracts;
using DeviceVision.Api.Data;
using DeviceVision.Api.Domain;
using DeviceVision.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DeviceVision.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Roles = "Admin")]
public sealed class UsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public UsersController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<UserDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<UserDto>>> GetAll(CancellationToken ct)
    {
        var users = await _db.Users.AsNoTracking().OrderBy(u => u.Id).ToListAsync(ct);
        return Ok(users.Select(u => u.ToDto()).ToList());
    }

    [HttpPost]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<UserDto>> Create([FromBody] CreateUserRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(typeof(UserRole), request.Role))
        {
            throw new BusinessRuleException("无效的用户角色。");
        }

        if (!PasswordPolicy.IsSatisfiedBy(request.Password))
        {
            throw new BusinessRuleException("密码至少 8 位，且必须同时包含字母和数字。");
        }

        var userName = request.UserName.Trim();
        var normalized = userName.ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.UserName.ToLower() == normalized, ct))
        {
            throw new ConflictException($"用户名 {userName} 已存在。");
        }

        var user = new User
        {
            UserName = userName,
            DisplayName = request.DisplayName.Trim(),
            PasswordHash = PasswordHasher.Hash(request.Password),
            Role = request.Role,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("user.create", "User", user.Id.ToString(), $"userName={user.UserName}; role={user.Role}", ct: ct);
        return Created($"/api/users/{user.Id}", user.ToDto());
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserDto>> Update(int id, [FromBody] UpdateUserRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(typeof(UserRole), request.Role))
        {
            throw new BusinessRuleException("无效的用户角色。");
        }

        var user = await _db.Users.SingleOrDefaultAsync(u => u.Id == id, ct)
                   ?? throw new NotFoundException("用户不存在。");

        var removesAdmin = user.Role == UserRole.Admin && user.IsActive && (request.Role != UserRole.Admin || !request.IsActive);
        if (removesAdmin)
        {
            var otherActiveAdmins = await _db.Users.CountAsync(
                u => u.Id != id && u.IsActive && u.Role == UserRole.Admin, ct);
            if (otherActiveAdmins == 0)
            {
                throw new BusinessRuleException("系统至少需要保留一个启用的管理员账号。");
            }
        }

        if (!string.IsNullOrWhiteSpace(request.NewPassword))
        {
            if (!PasswordPolicy.IsSatisfiedBy(request.NewPassword))
            {
                throw new BusinessRuleException("密码至少 8 位，且必须同时包含字母和数字。");
            }

            user.PasswordHash = PasswordHasher.Hash(request.NewPassword);
        }

        user.DisplayName = request.DisplayName.Trim();
        user.Role = request.Role;
        user.IsActive = request.IsActive;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("user.update", "User", user.Id.ToString(), $"role={user.Role}; isActive={user.IsActive}; passwordReset={!string.IsNullOrWhiteSpace(request.NewPassword)}", ct: ct);
        return Ok(user.ToDto());
    }
}
