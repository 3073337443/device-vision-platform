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
[Route("api/inspections")]
[Authorize]
public sealed class InspectionsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly InspectionStatsService _stats;

    public InspectionsController(AppDbContext db, AuditService audit, InspectionStatsService stats)
    {
        _db = db;
        _audit = audit;
        _stats = stats;
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Operator")]
    [ProducesResponseType(typeof(InspectionDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<InspectionDto>> Create([FromBody] CreateInspectionRequest request, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var inspectedAt = request.InspectedAtUtc ?? now;
        inspectedAt = inspectedAt.Kind switch
        {
            DateTimeKind.Utc => inspectedAt,
            DateTimeKind.Local => inspectedAt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(inspectedAt, DateTimeKind.Utc)
        };

        if (inspectedAt > now.AddMinutes(5))
        {
            throw new BusinessRuleException("检测时间不能晚于当前时间。");
        }

        if (inspectedAt < now.AddDays(-365))
        {
            throw new BusinessRuleException("检测时间超过 365 天，拒绝入库。");
        }

        var defectType = request.Result == InspectionResult.NG
            ? (string.IsNullOrWhiteSpace(request.DefectType) ? "未分类" : request.DefectType.Trim())
            : null;

        var record = new InspectionRecord
        {
            Station = request.Station.Trim(),
            ProductCode = Clean(request.ProductCode),
            BatchNo = Clean(request.BatchNo),
            Result = request.Result,
            DefectType = defectType,
            Confidence = request.Confidence,
            MeasuredWidthMm = request.MeasuredWidthMm,
            MeasuredHeightMm = request.MeasuredHeightMm,
            StandardWidthMm = request.StandardWidthMm,
            ToleranceMm = request.ToleranceMm,
            DurationMs = request.DurationMs,
            ImagePath = Clean(request.ImagePath),
            Source = string.IsNullOrWhiteSpace(request.Source) ? "Vision" : request.Source.Trim(),
            OperatorName = User.Identity?.Name ?? "unknown",
            Notes = Clean(request.Notes),
            InspectedAtUtc = inspectedAt,
            CreatedAtUtc = now
        };

        _db.Inspections.Add(record);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(
            "inspection.create",
            "InspectionRecord",
            record.Id.ToString(),
            $"station={record.Station}; result={record.Result}; defect={record.DefectType ?? "-"}; product={record.ProductCode ?? "-"}",
            ct: ct);

        return Created($"/api/inspections/{record.Id}", record.ToDto());
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<InspectionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<InspectionDto>>> GetAll(
        [FromQuery] InspectionResult? result,
        [FromQuery] string? station,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        (page, pageSize) = QueryPaging.Normalize(page, pageSize);

        if (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value > toUtc.Value)
        {
            throw new BusinessRuleException("开始时间不能晚于结束时间。");
        }

        var query = _db.Inspections.AsNoTracking().AsQueryable();
        if (result.HasValue) query = query.Where(i => i.Result == result.Value);
        if (!string.IsNullOrWhiteSpace(station))
        {
            var s = station.Trim();
            query = query.Where(i => i.Station.Contains(s));
        }

        if (fromUtc.HasValue) query = query.Where(i => i.InspectedAtUtc >= NormalizeUtc(fromUtc.Value));
        if (toUtc.HasValue) query = query.Where(i => i.InspectedAtUtc <= NormalizeUtc(toUtc.Value));

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(i => i.InspectedAtUtc)
            .ThenByDescending(i => i.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Ok(new PagedResult<InspectionDto>(items.Select(i => i.ToDto()).ToList(), total, page, pageSize));
    }

    [HttpGet("stats")]
    [ProducesResponseType(typeof(InspectionStatsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<InspectionStatsDto>> GetStats([FromQuery] int days = 7, CancellationToken ct = default)
    {
        return Ok(await _stats.GetStatsAsync(days, ct));
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(InspectionDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<InspectionDto>> GetById(long id, CancellationToken ct)
    {
        var record = await _db.Inspections.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct)
                     ?? throw new NotFoundException("检测记录不存在。");
        return Ok(record.ToDto());
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
