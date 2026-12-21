using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using DeviceVision.Api.Domain;

namespace DeviceVision.Api.Contracts;

public sealed record AlarmDto(
    long Id,
    int DeviceId,
    string DeviceCode,
    string DeviceName,
    AlarmSeverity Severity,
    string Message,
    double TriggerValue,
    AlarmStatus Status,
    DateTime CreatedAtUtc,
    DateTime? AcknowledgedAtUtc,
    string? AcknowledgedBy,
    DateTime? ResolvedAtUtc,
    string? ResolvedBy);

public sealed class CreateCommandRequest
{
    [Required(ErrorMessage = "指令类型不能为空")]
    [StringLength(40, MinimumLength = 1)]
    public string Type { get; set; } = string.Empty;

    public JsonElement? Payload { get; set; }
}

public sealed record CommandDto(
    long Id,
    int DeviceId,
    string DeviceCode,
    string DeviceName,
    string Type,
    string? PayloadJson,
    CommandStatus Status,
    string CreatedBy,
    DateTime CreatedAtUtc,
    DateTime? SentAtUtc,
    DateTime? CompletedAtUtc,
    string? ResultMessage);

public sealed record CollectorCommandDto(long Id, int DeviceId, string Type, string? PayloadJson);

public sealed class CommandResultRequest
{
    public bool Success { get; set; }

    [StringLength(500)]
    public string? Message { get; set; }
}

public sealed class CreateInspectionRequest
{
    [Required(ErrorMessage = "工位不能为空")]
    [StringLength(64, MinimumLength = 1)]
    public string Station { get; set; } = string.Empty;

    [StringLength(64)]
    public string? ProductCode { get; set; }

    [StringLength(64)]
    public string? BatchNo { get; set; }

    public InspectionResult Result { get; set; }

    [StringLength(64)]
    public string? DefectType { get; set; }

    [Range(0d, 1d, ErrorMessage = "置信度必须在 0 到 1 之间")]
    public double? Confidence { get; set; }

    [Range(-1_000_000d, 1_000_000d)]
    public double? MeasuredWidthMm { get; set; }

    [Range(-1_000_000d, 1_000_000d)]
    public double? MeasuredHeightMm { get; set; }

    [Range(-1_000_000d, 1_000_000d)]
    public double? StandardWidthMm { get; set; }

    [Range(-1_000_000d, 1_000_000d)]
    public double? ToleranceMm { get; set; }

    [Range(0, 3_600_000)]
    public int DurationMs { get; set; }

    [StringLength(500)]
    public string? ImagePath { get; set; }

    [StringLength(32)]
    public string? Source { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }

    public DateTime? InspectedAtUtc { get; set; }
}

public sealed record InspectionDto(
    long Id,
    string Station,
    string? ProductCode,
    string? BatchNo,
    InspectionResult Result,
    string? DefectType,
    double? Confidence,
    double? MeasuredWidthMm,
    double? MeasuredHeightMm,
    double? StandardWidthMm,
    double? ToleranceMm,
    int DurationMs,
    string? ImagePath,
    string? Source,
    string? OperatorName,
    string? Notes,
    DateTime InspectedAtUtc,
    DateTime CreatedAtUtc);

public sealed record InspectionDailyStat(DateOnly Date, int Total, int Ok, int Ng, double YieldRate);

public sealed record DefectStat(string DefectType, int Count);

public sealed record InspectionStatsDto(
    int Days,
    int Total,
    int Ok,
    int Ng,
    double YieldRate,
    double AverageDurationMs,
    IReadOnlyList<InspectionDailyStat> Daily,
    IReadOnlyList<DefectStat> Defects);

public sealed record DashboardDailyPoint(DateOnly Date, int Alarms, int Inspections, int Ok, int Ng, double YieldRate);

public sealed record DashboardSummaryDto(
    int DeviceTotal,
    int DeviceOnline,
    int DeviceOffline,
    int DeviceDisabled,
    int GroupCount,
    long TelemetryLast24h,
    int AlarmsOpen,
    int AlarmsAcknowledged,
    int AlarmsCriticalOpen,
    int AlarmsLast24h,
    int InspectionsTodayTotal,
    int InspectionsTodayOk,
    int InspectionsTodayNg,
    double InspectionsTodayYieldRate,
    IReadOnlyList<DashboardDailyPoint> DailyTrend,
    IReadOnlyList<AlarmDto> RecentAlarms,
    IReadOnlyList<InspectionDto> RecentInspections);

public sealed record AuditLogDto(
    long Id,
    string? UserId,
    string UserName,
    string Action,
    string? EntityType,
    string? EntityId,
    string? Detail,
    string? IpAddress,
    DateTime CreatedAtUtc);
