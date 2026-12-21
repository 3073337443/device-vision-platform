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
[Route("api/device-groups")]
[Authorize]
public sealed class DeviceGroupsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public DeviceGroupsController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<DeviceGroupDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DeviceGroupDto>>> GetAll(CancellationToken ct)
    {
        var groups = await _db.DeviceGroups
            .AsNoTracking()
            .OrderBy(g => g.Id)
            .Select(g => new DeviceGroupDto(g.Id, g.Name, g.Description, g.Devices.Count, g.CreatedAtUtc))
            .ToListAsync(ct);

        return Ok(groups);
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Operator")]
    [ProducesResponseType(typeof(DeviceGroupDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<DeviceGroupDto>> Create([FromBody] SaveDeviceGroupRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        var normalized = name.ToLowerInvariant();
        if (await _db.DeviceGroups.AnyAsync(g => g.Name.ToLower() == normalized, ct))
        {
            throw new ConflictException($"分组名称 {name} 已存在。");
        }

        var group = new DeviceGroup
        {
            Name = name,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.DeviceGroups.Add(group);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("device-group.create", "DeviceGroup", group.Id.ToString(), $"name={group.Name}", ct: ct);

        var dto = new DeviceGroupDto(group.Id, group.Name, group.Description, 0, group.CreatedAtUtc);
        return Created($"/api/device-groups/{group.Id}", dto);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin,Operator")]
    [ProducesResponseType(typeof(DeviceGroupDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DeviceGroupDto>> Update(int id, [FromBody] SaveDeviceGroupRequest request, CancellationToken ct)
    {
        var group = await _db.DeviceGroups.SingleOrDefaultAsync(g => g.Id == id, ct)
                    ?? throw new NotFoundException("设备分组不存在。");

        var name = request.Name.Trim();
        var normalized = name.ToLowerInvariant();
        if (await _db.DeviceGroups.AnyAsync(g => g.Id != id && g.Name.ToLower() == normalized, ct))
        {
            throw new ConflictException($"分组名称 {name} 已存在。");
        }

        group.Name = name;
        group.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("device-group.update", "DeviceGroup", group.Id.ToString(), $"name={group.Name}", ct: ct);

        var deviceCount = await _db.Devices.CountAsync(d => d.GroupId == id, ct);
        return Ok(new DeviceGroupDto(group.Id, group.Name, group.Description, deviceCount, group.CreatedAtUtc));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin,Operator")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var group = await _db.DeviceGroups.SingleOrDefaultAsync(g => g.Id == id, ct)
                    ?? throw new NotFoundException("设备分组不存在。");

        if (await _db.Devices.AnyAsync(d => d.GroupId == id, ct))
        {
            throw new ConflictException("分组下存在设备，请先移除或调整设备后再删除分组。");
        }

        _db.DeviceGroups.Remove(group);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("device-group.delete", "DeviceGroup", id.ToString(), $"name={group.Name}", ct: ct);
        return NoContent();
    }
}
