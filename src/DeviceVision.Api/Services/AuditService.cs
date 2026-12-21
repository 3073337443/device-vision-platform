using DeviceVision.Api.Data;
using DeviceVision.Api.Domain;

namespace DeviceVision.Api.Services;

/// <summary>
/// Writes an audit trail entry. Uses the same scoped DbContext so the entry is committed together
/// with the operation that produced it when called before SaveChanges, or right after otherwise.
/// </summary>
public sealed class AuditService
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AuditService(AppDbContext db, IHttpContextAccessor httpContextAccessor)
    {
        _db = db;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task LogAsync(
        string action,
        string? entityType = null,
        string? entityId = null,
        string? detail = null,
        string? userNameOverride = null,
        CancellationToken ct = default)
    {
        var context = _httpContextAccessor.HttpContext;
        var principal = context?.User;

        var userName = userNameOverride ?? principal?.Identity?.Name ?? "system";
        var userId = principal?.FindFirst("sub")?.Value;
        var ip = context?.Connection.RemoteIpAddress?.ToString();

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            UserName = userName,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Detail = Truncate(detail, 1000),
            IpAddress = ip,
            CreatedAtUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
    }

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
