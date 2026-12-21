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

/// <summary>Machine-facing endpoints used by the collector worker. Authenticated with X-Api-Key.</summary>
[ApiController]
[Route("api/collector")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
public sealed class CollectorController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public CollectorController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet("devices")]
    [ProducesResponseType(typeof(IReadOnlyList<CollectorDeviceDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CollectorDeviceDto>>> GetDevices(CancellationToken ct)
    {
        var devices = await _db.Devices
            .AsNoTracking()
            .Where(d => d.IsEnabled)
            .OrderBy(d => d.GroupId)
            .ThenBy(d => d.Id)
            .Select(d => new CollectorDeviceDto(
                d.Id, d.Code, d.Name, d.GroupId, d.Unit, d.WarningThreshold, d.CriticalThreshold))
            .ToListAsync(ct);

        return Ok(devices);
    }

    [HttpGet("devices/{deviceId:int}/commands/next")]
    [ProducesResponseType(typeof(CollectorCommandDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<CollectorCommandDto>> GetNextCommand(int deviceId, CancellationToken ct)
    {
        if (!await _db.Devices.AnyAsync(d => d.Id == deviceId, ct))
        {
            throw new NotFoundException("设备不存在。");
        }

        var command = await _db.Commands
            .Where(c => c.DeviceId == deviceId && c.Status == CommandStatus.Pending)
            .OrderBy(c => c.Id)
            .FirstOrDefaultAsync(ct);

        if (command is null)
        {
            return NoContent();
        }

        command.Status = CommandStatus.Sent;
        command.SentAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return Ok(new CollectorCommandDto(command.Id, command.DeviceId, command.Type, command.PayloadJson));
    }

    [HttpPost("commands/{id:long}/result")]
    [ProducesResponseType(typeof(CommandDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CommandDto>> ReportCommandResult(
        long id,
        [FromBody] CommandResultRequest request,
        CancellationToken ct)
    {
        var command = await _db.Commands
            .Include(c => c.Device)
            .SingleOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NotFoundException("指令不存在。");

        if (command.Status is CommandStatus.Completed or CommandStatus.Failed)
        {
            return Ok(command.ToDto());
        }

        if (command.Status == CommandStatus.Pending)
        {
            throw new ConflictException("指令尚未下发，不能上报执行结果。");
        }

        command.Status = request.Success ? CommandStatus.Completed : CommandStatus.Failed;
        command.CompletedAtUtc = DateTime.UtcNow;
        command.ResultMessage = string.IsNullOrWhiteSpace(request.Message)
            ? (request.Success ? "执行成功" : "执行失败")
            : request.Message.Trim();

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(
            "command.result",
            "DeviceCommand",
            command.Id.ToString(),
            $"status={command.Status}; message={command.ResultMessage}",
            userNameOverride: "collector",
            ct: ct);

        return Ok(command.ToDto());
    }
}
