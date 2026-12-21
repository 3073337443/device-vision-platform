using DeviceVision.Api.Common;
using DeviceVision.Api.Contracts;
using DeviceVision.Api.Data;
using DeviceVision.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DeviceVision.Api.Services;

public sealed class DashboardService
{
    private readonly AppDbContext _db;
    private readonly MonitoringOptions _monitoring;

    public DashboardService(AppDbContext db, IOptions<MonitoringOptions> monitoring)
    {
        _db = db;
        _monitoring = monitoring.Value;
    }

    public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var cutoff = now.AddSeconds(-_monitoring.OfflineAfterSeconds);
        var todayUtc = now.Date;
        var trendStart = todayUtc.AddDays(-6);

        var devices = await _db.Devices
            .AsNoTracking()
            .Select(d => new { d.IsEnabled, d.LastSeenAtUtc })
            .ToListAsync(ct);

        var online = devices.Count(d => d.IsEnabled && d.LastSeenAtUtc.HasValue && d.LastSeenAtUtc.Value >= cutoff);
        var disabled = devices.Count(d => !d.IsEnabled);
        var offline = devices.Count - online - disabled;

        var groupCount = await _db.DeviceGroups.CountAsync(ct);
        var telemetryLast24h = await _db.Telemetries.CountAsync(t => t.ReceivedAtUtc >= now.AddHours(-24), ct);

        var alarmsOpen = await _db.Alarms.CountAsync(a => a.Status == AlarmStatus.Open, ct);
        var alarmsAcknowledged = await _db.Alarms.CountAsync(a => a.Status == AlarmStatus.Acknowledged, ct);
        var alarmsCriticalOpen = await _db.Alarms.CountAsync(a => a.Status != AlarmStatus.Resolved && a.Severity == AlarmSeverity.Critical, ct);
        var alarmsLast24h = await _db.Alarms.CountAsync(a => a.CreatedAtUtc >= now.AddHours(-24), ct);

        var alarmTimes = await _db.Alarms
            .AsNoTracking()
            .Where(a => a.CreatedAtUtc >= trendStart)
            .Select(a => a.CreatedAtUtc)
            .ToListAsync(ct);

        var inspectionRows = await _db.Inspections
            .AsNoTracking()
            .Where(i => i.InspectedAtUtc >= trendStart)
            .Select(i => new { i.InspectedAtUtc, i.Result })
            .ToListAsync(ct);

        var todayInspections = inspectionRows.Where(i => i.InspectedAtUtc >= todayUtc).ToList();
        var todayOk = todayInspections.Count(i => i.Result == InspectionResult.OK);

        var dailyTrend = new List<DashboardDailyPoint>(7);
        for (var offset = 0; offset < 7; offset++)
        {
            var day = trendStart.AddDays(offset);
            var dayInspections = inspectionRows.Where(i => i.InspectedAtUtc.Date == day).ToList();
            var dayOk = dayInspections.Count(i => i.Result == InspectionResult.OK);
            dailyTrend.Add(new DashboardDailyPoint(
                DateOnly.FromDateTime(day),
                alarmTimes.Count(t => t.Date == day),
                dayInspections.Count,
                dayOk,
                dayInspections.Count - dayOk,
                InspectionStatsService.YieldRate(dayOk, dayInspections.Count)));
        }

        var recentAlarms = await _db.Alarms
            .AsNoTracking()
            .Include(a => a.Device)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(5)
            .ToListAsync(ct);

        var recentInspections = await _db.Inspections
            .AsNoTracking()
            .OrderByDescending(i => i.InspectedAtUtc)
            .Take(5)
            .ToListAsync(ct);

        return new DashboardSummaryDto(
            DeviceTotal: devices.Count,
            DeviceOnline: online,
            DeviceOffline: offline,
            DeviceDisabled: disabled,
            GroupCount: groupCount,
            TelemetryLast24h: telemetryLast24h,
            AlarmsOpen: alarmsOpen,
            AlarmsAcknowledged: alarmsAcknowledged,
            AlarmsCriticalOpen: alarmsCriticalOpen,
            AlarmsLast24h: alarmsLast24h,
            InspectionsTodayTotal: todayInspections.Count,
            InspectionsTodayOk: todayOk,
            InspectionsTodayNg: todayInspections.Count - todayOk,
            InspectionsTodayYieldRate: InspectionStatsService.YieldRate(todayOk, todayInspections.Count),
            DailyTrend: dailyTrend,
            RecentAlarms: recentAlarms.Select(a => a.ToDto()).ToList(),
            RecentInspections: recentInspections.Select(i => i.ToDto()).ToList());
    }
}
