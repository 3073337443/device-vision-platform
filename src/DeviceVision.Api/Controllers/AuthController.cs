using DeviceVision.Api.Auth;
using DeviceVision.Api.Contracts;
using DeviceVision.Api.Data;
using DeviceVision.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace DeviceVision.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TokenService _tokenService;
    private readonly AuditService _audit;
    private readonly ILogger<AuthController> _logger;

    public AuthController(AppDbContext db, TokenService tokenService, AuditService audit, ILogger<AuthController> logger)
    {
        _db = db;
        _tokenService = tokenService;
        _audit = audit;
        _logger = logger;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var userName = request.UserName.Trim();
        var normalized = userName.ToLowerInvariant();

        var user = await _db.Users.SingleOrDefaultAsync(u => u.UserName.ToLower() == normalized, ct);

        if (user is null)
        {
            PasswordHasher.PerformDummyVerify(request.Password);
            _logger.LogWarning("Login failed for unknown user {UserName}", userName);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "登录失败", detail: "用户名或密码错误。");
        }

        var passwordValid = PasswordHasher.Verify(request.Password, user.PasswordHash);
        if (!passwordValid || !user.IsActive)
        {
            _logger.LogWarning("Login failed for user {UserName}", user.UserName);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "登录失败", detail: "用户名或密码错误。");
        }

        user.LastLoginAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        var (token, expiresAt) = _tokenService.CreateToken(user);
        await _audit.LogAsync("auth.login", "User", user.Id.ToString(), null, user.UserName, ct);

        return Ok(new LoginResponse(token, expiresAt, user.ToDto()));
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct)
    {
        var sub = User.FindFirst("sub")?.Value;
        if (!int.TryParse(sub, out var userId))
        {
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "未认证", detail: "访问令牌缺少用户标识。");
        }

        var user = await _db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || !user.IsActive)
        {
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "未认证", detail: "账号不存在或已停用。");
        }

        return Ok(user.ToDto());
    }
}
