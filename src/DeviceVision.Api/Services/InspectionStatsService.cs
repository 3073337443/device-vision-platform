using DeviceVision.Api.Contracts;
using DeviceVision.Api.Data;
using DeviceVision.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace DeviceVision.Api.Services;

public sealed class InspectionStatsService
{
    private readonly AppDbContext _db;

    public InspectionStatsService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<InspectionStatsDto> GetStatsAsync(int days, CancellationToken ct = default)
    {
        days = Math.Clamp(days, 1, 90);
        var todayUtc = DateTime.UtcNow.Date;
        var fromUtc = todayUtc.AddDays(-(days - 1));

        var rows = await _db.Inspections
            .AsNoTracking()
            .Where(i => i.InspectedAtUtc >= fromUtc)
            .Select(i => new { i.Result, i.InspectedAtUtc, i.DefectType, i.DurationMs })
            .ToListAsync(ct);

        var total = rows.Count;
        var ok = rows.Count(r => r.Result == InspectionResult.OK);
        var ng = total - ok;
        var averageDuration = total == 0 ? 0 : Math.Round(rows.Average(r => (double)r.DurationMs), 1);

        var daily = new List<InspectionDailyStat>(days);
        for (var offset = 0; offset < days; offset++)
        {
            var day = fromUtc.AddDays(offset);
            var dayRows = rows.Where(r => r.InspectedAtUtc.Date == day).ToList();
            var dayOk = dayRows.Count(r => r.Result == InspectionResult.OK);
            daily.Add(new InspectionDailyStat(
                DateOnly.FromDateTime(day),
                dayRows.Count,
                dayOk,
                dayRows.Count - dayOk,
                YieldRate(dayOk, dayRows.Count)));
        }

        var defects = rows
            .Where(r => r.Result == InspectionResult.NG && !string.IsNullOrWhiteSpace(r.DefectType))
            .GroupBy(r => r.DefectType!.Trim())
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Take(10)
            .Select(g => new DefectStat(g.Key, g.Count()))
            .ToList();

        return new InspectionStatsDto(days, total, ok, ng, YieldRate(ok, total), averageDuration, daily, defects);
    }

    public static double YieldRate(int ok, int total) =>
        total == 0 ? 0 : Math.Round(ok * 100.0 / total, 2);
}
