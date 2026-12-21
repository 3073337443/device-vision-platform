using DeviceVision.Api.Common;
using DeviceVision.Api.Contracts;
using DeviceVision.Api.Data;
using DeviceVision.Api.Domain;
using DeviceVision.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DeviceVision.Api.Controllers;

[ApiController]
[Route("api/devices")]
[Authorize]
public sealed class DevicesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly MonitoringOptions _monitoring;

    public DevicesController(AppDbContext db, AuditService audit, IOptions<MonitoringOptions> monitoring)
    {
        _db = db;
        _audit = audit;
        _monitoring = monitoring.Value;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<DeviceDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<DeviceDto>>> GetAll(
        [FromQuery] int? groupId,
        [FromQuery] string? status,
        [FromQuery] string? keyword,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        (page, pageSize) = QueryPaging.Normalize(page, pageSize);
        var cutoff = DateTime.UtcNow.AddSeconds(-_monitoring.OfflineAfterSeconds);

        var query = _db.Devices.AsNoTracking().AsQueryable();

        if (groupId.HasValue)
        {
            query = query.Where(d => d.GroupId == groupId.Value);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var k = keyword.Trim();
            query = query.Where(d => d.Name.Contains(k) || d.Code.Contains(k));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = status.Trim().ToLowerInvariant() switch
            {
                "online" => query.Where(d => d.IsEnabled && d.LastSeenAtUtc != null && d.LastSeenAtUtc >= cutoff),
                "offline" => query.Where(d => d.IsEnabled && (d.LastSeenAtUtc == null || d.LastSeenAtUtc < cutoff)),
                "disabled" => query.Where(d => !d.IsEnabled),
                _ => throw new BusinessRuleException("status 仅支持 online、offline、disabled。")
            };
        }

        var total = await query.CountAsync(ct);
        var items = await Project(query.OrderBy(d => d.Id).Skip((page - 1) * pageSize).Take(pageSize), cutoff).ToListAsync(ct);
        return Ok(new PagedResult<DeviceDto>(items, total, page, pageSize));
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(DeviceDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DeviceDto>> GetById(int id, CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow.AddSeconds(-_monitoring.OfflineAfterSeconds);
        var dto = await Project(_db.Devices.AsNoTracking().Where(d => d.Id == id), cutoff).SingleOrDefaultAsync(ct)
                  ?? throw new NotFoundException("设备不存在。");
        return Ok(dto);
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Operator")]
    [ProducesResponseType(typeof(DeviceDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<DeviceDto>> Create([FromBody] SaveDeviceRequest request, CancellationToken ct)
    {
        await ValidateRequestAsync(request, null, ct);
        var now = DateTime.UtcNow;

        var device = new Device
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            GroupId = request.GroupId,
            Model = Clean(request.Model),
            Location = Clean(request.Location),
            Unit = request.Unit.Trim(),
            WarningThreshold = request.WarningThreshold,
            CriticalThreshold = request.CriticalThreshold,
            IsEnabled = request.IsEnabled,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.Devices.Add(device);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("device.create", "Device", device.Id.ToString(), $"code={device.Code}; name={device.Name}", ct: ct);

        var cutoff = now.AddSeconds(-_monitoring.OfflineAfterSeconds);
        var dto = await Project(_db.Devices.AsNoTracking().Where(d => d.Id == device.Id), cutoff).SingleAsync(ct);
        return Created($"/api/devices/{device.Id}", dto);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin,Operator")]
    [ProducesResponseType(typeof(DeviceDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DeviceDto>> Update(int id, [FromBody] SaveDeviceRequest request, CancellationToken ct)
    {
        var device = await _db.Devices.SingleOrDefaultAsync(d => d.Id == id, ct)
                     ?? throw new NotFoundException("设备不存在。");

        await ValidateRequestAsync(request, id, ct);

        device.Code = request.Code.Trim();
        device.Name = request.Name.Trim();
        device.GroupId = request.GroupId;
        device.Model = Clean(request.Model);
        device.Location = Clean(request.Location);
        device.Unit = request.Unit.Trim();
        device.WarningThreshold = request.WarningThreshold;
        device.CriticalThreshold = request.CriticalThreshold;
        device.IsEnabled = request.IsEnabled;
        device.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("device.update", "Device", device.Id.ToString(), $"code={device.Code}; name={device.Name}; enabled={device.IsEnabled}", ct: ct);

        var cutoff = DateTime.UtcNow.AddSeconds(-_monitoring.OfflineAfterSeconds);
        var dto = await Project(_db.Devices.AsNoTracking().Where(d => d.Id == device.Id), cutoff).SingleAsync(ct);
        return Ok(dto);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin,Operator")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var device = await _db.Devices.SingleOrDefaultAsync(d => d.Id == id, ct)
                     ?? throw new NotFoundException("设备不存在。");

        var hasHistory = await _db.Telemetries.AnyAsync(t => t.DeviceId == id, ct)
                         || await _db.Alarms.AnyAsync(a => a.DeviceId == id, ct)
                         || await _db.Commands.AnyAsync(c => c.DeviceId == id, ct);

        if (hasHistory)
        {
            throw new ConflictException("设备存在遥测、告警或指令历史，无法删除；请改为停用设备。");
        }

        _db.Devices.Remove(device);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("device.delete", "Device", id.ToString(), $"code={device.Code}", ct: ct);
        return NoContent();
    }

    [HttpGet("{id:int}/telemetry/latest")]
    [ProducesResponseType(typeof(IReadOnlyList<TelemetryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TelemetryDto>>> GetLatestTelemetry(
        int id,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var device = await _db.Devices.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct)
                     ?? throw new NotFoundException("设备不存在。");
        limit = Math.Clamp(limit, 1, 200);

        var items = await _db.Telemetries
            .AsNoTracking()
            .Where(t => t.DeviceId == id)
            .OrderByDescending(t => t.CollectedAtUtc)
            .ThenByDescending(t => t.Id)
            .Take(limit)
            .Select(t => new TelemetryDto(
                t.Id, t.DeviceId, device.Code, device.Name, device.Unit,
                t.Value, t.Quality, t.CollectedAtUtc, t.ReceivedAtUtc))
            .ToListAsync(ct);

        return Ok(items);
    }

    private IQueryable<DeviceDto> Project(IQueryable<Device> query, DateTime cutoff) =>
        query.Select(d => new DeviceDto(
            d.Id,
            d.Code,
            d.Name,
            d.GroupId,
            d.Group != null ? d.Group.Name : string.Empty,
            d.Model,
            d.Location,
            d.Unit,
            d.WarningThreshold,
            d.CriticalThreshold,
            d.IsEnabled,
            !d.IsEnabled ? "Disabled" : (d.LastSeenAtUtc != null && d.LastSeenAtUtc >= cutoff ? "Online" : "Offline"),
            d.LastSeenAtUtc,
            _db.Telemetries
                .Where(t => t.DeviceId == d.Id)
                .OrderByDescending(t => t.CollectedAtUtc)
                .ThenByDescending(t => t.Id)
                .Select(t => (double?)t.Value)
                .FirstOrDefault(),
            _db.Telemetries
                .Where(t => t.DeviceId == d.Id)
                .OrderByDescending(t => t.CollectedAtUtc)
                .ThenByDescending(t => t.Id)
                .Select(t => (DateTime?)t.CollectedAtUtc)
                .FirstOrDefault(),
            d.CreatedAtUtc,
            d.UpdatedAtUtc));

    private async Task ValidateRequestAsync(SaveDeviceRequest request, int? excludeId, CancellationToken ct)
    {
        if (!await _db.DeviceGroups.AnyAsync(g => g.Id == request.GroupId, ct))
        {
            throw new BusinessRuleException("指定的设备分组不存在。");
        }

        if (request.WarningThreshold.HasValue && request.CriticalThreshold.HasValue &&
            request.CriticalThreshold.Value < request.WarningThreshold.Value)
        {
            throw new BusinessRuleException("严重阈值不能低于预警阈值。");
        }

        var code = request.Code.Trim().ToLowerInvariant();
        var duplicate = await _db.Devices.AnyAsync(
            d => d.Code.ToLower() == code && (excludeId == null || d.Id != excludeId.Value), ct);
        if (duplicate)
        {
            throw new ConflictException($"设备编码 {request.Code.Trim()} 已存在。");
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
