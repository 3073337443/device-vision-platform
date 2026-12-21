using System.Text.Json;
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
[Route("api/commands")]
[Authorize]
public sealed class CommandsController : ControllerBase
{
    private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "set_interval", "reboot", "calibrate"
    };

    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public CommandsController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<CommandDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<CommandDto>>> GetAll(
        [FromQuery] int? deviceId,
        [FromQuery] CommandStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        (page, pageSize) = QueryPaging.Normalize(page, pageSize);

        var query = _db.Commands.AsNoTracking().AsQueryable();
        if (deviceId.HasValue) query = query.Where(c => c.DeviceId == deviceId.Value);
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .Include(c => c.Device)
            .OrderByDescending(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Ok(new PagedResult<CommandDto>(items.Select(c => c.ToDto()).ToList(), total, page, pageSize));
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(CommandDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CommandDto>> GetById(long id, CancellationToken ct)
    {
        var command = await _db.Commands.AsNoTracking().Include(c => c.Device).SingleOrDefaultAsync(c => c.Id == id, ct)
                      ?? throw new NotFoundException("指令不存在。");
        return Ok(command.ToDto());
    }

    [HttpPost("/api/devices/{deviceId:int}/commands")]
    [Authorize(Roles = "Admin,Operator")]
    [ProducesResponseType(typeof(CommandDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<CommandDto>> Create(
        int deviceId,
        [FromBody] CreateCommandRequest request,
        CancellationToken ct)
    {
        var device = await _db.Devices.SingleOrDefaultAsync(d => d.Id == deviceId, ct)
                     ?? throw new NotFoundException("设备不存在。");

        if (!device.IsEnabled)
        {
            throw new BusinessRuleException("设备已停用，无法下发指令。");
        }

        var type = request.Type.Trim().ToLowerInvariant();
        if (!AllowedTypes.Contains(type))
        {
            throw new BusinessRuleException("不支持的指令类型，允许：set_interval、reboot、calibrate。");
        }

        var payload = request.Payload;
        string? payloadJson = null;

        if (payload.HasValue && payload.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            if (payload.Value.ValueKind != JsonValueKind.Object)
            {
                throw new BusinessRuleException("payload 必须是 JSON 对象。");
            }

            payloadJson = payload.Value.GetRawText();
            if (payloadJson.Length > 2000)
            {
                throw new BusinessRuleException("payload 过大（最多 2000 字符）。");
            }
        }

        if (type == "set_interval")
        {
            if (!payload.HasValue || payload.Value.ValueKind != JsonValueKind.Object ||
                !payload.Value.TryGetProperty("intervalSeconds", out var intervalElement) ||
                intervalElement.ValueKind != JsonValueKind.Number ||
                !intervalElement.TryGetInt32(out var interval) ||
                interval < 1 || interval > 3600)
            {
                throw new BusinessRuleException("set_interval 指令需在 payload 中提供 intervalSeconds（1–3600 的整数）。");
            }
        }

        var command = new DeviceCommand
        {
            DeviceId = device.Id,
            Type = type,
            PayloadJson = payloadJson,
            Status = CommandStatus.Pending,
            CreatedBy = User.Identity?.Name ?? "unknown",
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.Commands.Add(command);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(
            "command.create",
            "DeviceCommand",
            command.Id.ToString(),
            $"device={device.Code}; type={type}; payload={payloadJson}",
            ct: ct);

        command.Device = device;
        return Created($"/api/commands/{command.Id}", command.ToDto());
    }
}
