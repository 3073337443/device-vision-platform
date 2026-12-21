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
[Route("api/alarms")]
[Authorize]
public sealed class AlarmsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public AlarmsController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<AlarmDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AlarmDto>>> GetAll(
        [FromQuery] AlarmStatus? status,
        [FromQuery] AlarmSeverity? severity,
        [FromQuery] int? deviceId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        (page, pageSize) = QueryPaging.Normalize(page, pageSize);

        var query = _db.Alarms.AsNoTracking().AsQueryable();
        if (status.HasValue) query = query.Where(a => a.Status == status.Value);
        if (severity.HasValue) query = query.Where(a => a.Severity == severity.Value);
        if (deviceId.HasValue) query = query.Where(a => a.DeviceId == deviceId.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .Include(a => a.Device)
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Ok(new PagedResult<AlarmDto>(items.Select(a => a.ToDto()).ToList(), total, page, pageSize));
    }

    [HttpPost("{id:long}/ack")]
    [Authorize(Roles = "Admin,Operator")]
    [ProducesResponseType(typeof(AlarmDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AlarmDto>> Acknowledge(long id, CancellationToken ct)
    {
        var alarm = await _db.Alarms.Include(a => a.Device).SingleOrDefaultAsync(a => a.Id == id, ct)
                    ?? throw new NotFoundException("告警不存在。");

        if (alarm.Status == AlarmStatus.Resolved)
        {
            throw new ConflictException("告警已解决，不能再确认。");
        }

        if (alarm.Status == AlarmStatus.Open)
        {
            alarm.Status = AlarmStatus.Acknowledged;
            alarm.AcknowledgedAtUtc = DateTime.UtcNow;
            alarm.AcknowledgedBy = User.Identity?.Name ?? "unknown";
            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("alarm.ack", "Alarm", alarm.Id.ToString(), alarm.Message, ct: ct);
        }

        return Ok(alarm.ToDto());
    }

    [HttpPost("{id:long}/resolve")]
    [Authorize(Roles = "Admin,Operator")]
    [ProducesResponseType(typeof(AlarmDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AlarmDto>> Resolve(long id, CancellationToken ct)
    {
        var alarm = await _db.Alarms.Include(a => a.Device).SingleOrDefaultAsync(a => a.Id == id, ct)
                    ?? throw new NotFoundException("告警不存在。");

        if (alarm.Status == AlarmStatus.Resolved)
        {
            return Ok(alarm.ToDto());
        }

        var now = DateTime.UtcNow;
        var userName = User.Identity?.Name ?? "unknown";
        if (alarm.AcknowledgedAtUtc is null)
        {
            alarm.AcknowledgedAtUtc = now;
            alarm.AcknowledgedBy = userName;
        }

        alarm.Status = AlarmStatus.Resolved;
        alarm.ResolvedAtUtc = now;
        alarm.ResolvedBy = userName;

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("alarm.resolve", "Alarm", alarm.Id.ToString(), alarm.Message, ct: ct);

        return Ok(alarm.ToDto());
    }
}
