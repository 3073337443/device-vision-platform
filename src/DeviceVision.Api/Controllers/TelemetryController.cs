using DeviceVision.Api.Auth;
using DeviceVision.Api.Common;
using DeviceVision.Api.Contracts;
using DeviceVision.Api.Data;
using DeviceVision.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DeviceVision.Api.Controllers;

[ApiController]
[Route("api/telemetry")]
public sealed class TelemetryController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TelemetryService _telemetry;

    public TelemetryController(AppDbContext db, TelemetryService telemetry)
    {
        _db = db;
        _telemetry = telemetry;
    }

    /// <summary>Collector ingestion endpoint. Authenticated with X-Api-Key.</summary>
    [HttpPost("batch")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
    [ProducesResponseType(typeof(TelemetryBatchResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<TelemetryBatchResponse>> Batch(
        [FromBody] TelemetryBatchRequest request,
        CancellationToken ct)
    {
        var result = await _telemetry.IngestAsync(request.Samples, ct);
        return Ok(result);
    }

    [HttpGet]
    [Authorize]
    [ProducesResponseType(typeof(PagedResult<TelemetryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<TelemetryDto>>> Query(
        [FromQuery] int? deviceId,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        (page, pageSize) = QueryPaging.Normalize(page, pageSize, defaultSize: 50);

        if (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value > toUtc.Value)
        {
            throw new BusinessRuleException("开始时间不能晚于结束时间。");
        }

        var query = _db.Telemetries.AsNoTracking().AsQueryable();

        if (deviceId.HasValue)
        {
            query = query.Where(t => t.DeviceId == deviceId.Value);
        }

        if (fromUtc.HasValue)
        {
            var from = NormalizeUtc(fromUtc.Value);
            query = query.Where(t => t.CollectedAtUtc >= from);
        }

        if (toUtc.HasValue)
        {
            var to = NormalizeUtc(toUtc.Value);
            query = query.Where(t => t.CollectedAtUtc <= to);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(t => t.CollectedAtUtc)
            .ThenByDescending(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new TelemetryDto(
                t.Id,
                t.DeviceId,
                t.Device != null ? t.Device.Code : string.Empty,
                t.Device != null ? t.Device.Name : string.Empty,
                t.Device != null ? t.Device.Unit : string.Empty,
                t.Value,
                t.Quality,
                t.CollectedAtUtc,
                t.ReceivedAtUtc))
            .ToListAsync(ct);

        return Ok(new PagedResult<TelemetryDto>(items, total, page, pageSize));
    }

    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
