using DeviceVision.Api.Contracts;
using DeviceVision.Api.Data;
using DeviceVision.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace DeviceVision.Api.Services;

public sealed class TelemetryService
{
    private readonly AppDbContext _db;

    public TelemetryService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<TelemetryBatchResponse> IngestAsync(
        IReadOnlyList<TelemetrySampleRequest> samples,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var errors = new List<string>();
        var accepted = 0;
        var duplicates = 0;
        var rejected = 0;
        var alarmsCreated = 0;

        var deviceIds = samples.Select(s => s.DeviceId).Distinct().ToList();
        var devices = await _db.Devices
            .Where(d => deviceIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, ct);

        var sampleIds = samples
            .Where(s => !string.IsNullOrWhiteSpace(s.SampleId))
            .Select(s => s.SampleId!.Trim())
            .Distinct()
            .ToList();

        var existingKeys = new HashSet<(int DeviceId, string SampleId)>();
        if (sampleIds.Count > 0)
        {
            var existing = await _db.Telemetries
                .AsNoTracking()
                .Where(t => t.SampleId != null && sampleIds.Contains(t.SampleId))
                .Select(t => new { t.DeviceId, t.SampleId })
                .ToListAsync(ct);

            foreach (var item in existing)
            {
                existingKeys.Add((item.DeviceId, item.SampleId!));
            }
        }

        var openAlarmKeys = new HashSet<(int DeviceId, AlarmSeverity Severity)>();
        var openAlarms = await _db.Alarms
            .AsNoTracking()
            .Where(a => a.Status != AlarmStatus.Resolved && deviceIds.Contains(a.DeviceId))
            .Select(a => new { a.DeviceId, a.Severity })
            .ToListAsync(ct);

        foreach (var item in openAlarms)
        {
            openAlarmKeys.Add((item.DeviceId, item.Severity));
        }

        var seenInBatch = new HashSet<(int DeviceId, string SampleId)>();
        var recordsToAdd = new List<TelemetryRecord>();
        var alarmsToAdd = new List<Alarm>();

        foreach (var sample in samples)
        {
            if (!devices.TryGetValue(sample.DeviceId, out var device))
            {
                rejected++;
                errors.Add($"设备 {sample.DeviceId} 不存在");
                continue;
            }

            if (!device.IsEnabled)
            {
                rejected++;
                errors.Add($"设备 {device.Code} 已停用");
                continue;
            }

            if (double.IsNaN(sample.Value) || double.IsInfinity(sample.Value))
            {
                rejected++;
                errors.Add($"设备 {device.Code} 的采样值无效");
                continue;
            }

            var collectedAt = sample.CollectedAtUtc ?? now;
            if (collectedAt.Kind != DateTimeKind.Utc)
            {
                collectedAt = collectedAt.ToUniversalTime();
            }

            if (collectedAt > now.AddMinutes(5))
            {
                rejected++;
                errors.Add($"设备 {device.Code} 的采集时间晚于当前时间");
                continue;
            }

            if (collectedAt < now.AddDays(-30))
            {
                rejected++;
                errors.Add($"设备 {device.Code} 的采集时间超过 30 天");
                continue;
            }

            var sampleId = string.IsNullOrWhiteSpace(sample.SampleId) ? null : sample.SampleId.Trim();
            if (sampleId is not null)
            {
                var key = (device.Id, sampleId);
                if (existingKeys.Contains(key) || !seenInBatch.Add(key))
                {
                    duplicates++;
                    continue;
                }
            }

            recordsToAdd.Add(new TelemetryRecord
            {
                DeviceId = device.Id,
                Value = sample.Value,
                Quality = string.IsNullOrWhiteSpace(sample.Quality) ? "good" : sample.Quality.Trim(),
                SampleId = sampleId,
                CollectedAtUtc = collectedAt,
                ReceivedAtUtc = now
            });

            accepted++;
            device.LastSeenAtUtc = now;

            var (severity, threshold) = EvaluateThreshold(device, sample.Value);
            if (severity.HasValue && threshold.HasValue)
            {
                var alarmKey = (device.Id, severity.Value);
                if (openAlarmKeys.Add(alarmKey))
                {
                    var level = severity.Value == AlarmSeverity.Critical ? "严重" : "预警";
                    alarmsToAdd.Add(new Alarm
                    {
                        DeviceId = device.Id,
                        Severity = severity.Value,
                        Message = $"{device.Name}（{device.Code}）当前值 {sample.Value:0.###}{device.Unit} 超过{level}阈值 {threshold.Value:0.###}{device.Unit}",
                        TriggerValue = sample.Value,
                        Status = AlarmStatus.Open,
                        CreatedAtUtc = now
                    });
                    alarmsCreated++;
                }
            }
        }

        if (recordsToAdd.Count > 0)
        {
            _db.Telemetries.AddRange(recordsToAdd);
        }

        if (alarmsToAdd.Count > 0)
        {
            _db.Alarms.AddRange(alarmsToAdd);
        }

        await _db.SaveChangesAsync(ct);

        return new TelemetryBatchResponse(accepted, duplicates, rejected, alarmsCreated, errors);
    }

    private static (AlarmSeverity? Severity, double? Threshold) EvaluateThreshold(Device device, double value)
    {
        if (device.CriticalThreshold.HasValue && value >= device.CriticalThreshold.Value)
        {
            return (AlarmSeverity.Critical, device.CriticalThreshold.Value);
        }

        if (device.WarningThreshold.HasValue && value >= device.WarningThreshold.Value)
        {
            return (AlarmSeverity.Warning, device.WarningThreshold.Value);
        }

        return (null, null);
    }
}
