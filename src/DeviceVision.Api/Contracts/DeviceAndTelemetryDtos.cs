using System.ComponentModel.DataAnnotations;

namespace DeviceVision.Api.Contracts;

public sealed record DeviceGroupDto(
    int Id,
    string Name,
    string? Description,
    int DeviceCount,
    DateTime CreatedAtUtc);

public sealed class SaveDeviceGroupRequest
{
    [Required(ErrorMessage = "分组名称不能为空")]
    [StringLength(100, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [StringLength(300)]
    public string? Description { get; set; }
}

public sealed record DeviceDto(
    int Id,
    string Code,
    string Name,
    int GroupId,
    string GroupName,
    string? Model,
    string? Location,
    string Unit,
    double? WarningThreshold,
    double? CriticalThreshold,
    bool IsEnabled,
    string Status,
    DateTime? LastSeenAtUtc,
    double? LatestValue,
    DateTime? LatestCollectedAtUtc,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed class SaveDeviceRequest
{
    [Required(ErrorMessage = "设备编码不能为空")]
    [StringLength(64, MinimumLength = 1)]
    [RegularExpression("^[A-Za-z0-9_.-]+$", ErrorMessage = "设备编码只能包含字母、数字、下划线、点和短横线")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "设备名称不能为空")]
    [StringLength(100, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "请选择设备分组")]
    public int GroupId { get; set; }

    [StringLength(100)]
    public string? Model { get; set; }

    [StringLength(200)]
    public string? Location { get; set; }

    [Required(ErrorMessage = "单位不能为空")]
    [StringLength(16, MinimumLength = 1)]
    public string Unit { get; set; } = string.Empty;

    [Range(-1_000_000d, 1_000_000_000d)]
    public double? WarningThreshold { get; set; }

    [Range(-1_000_000d, 1_000_000_000d)]
    public double? CriticalThreshold { get; set; }

    public bool IsEnabled { get; set; } = true;
}

public sealed record CollectorDeviceDto(
    int Id,
    string Code,
    string Name,
    int GroupId,
    string Unit,
    double? WarningThreshold,
    double? CriticalThreshold);

public sealed class TelemetrySampleRequest
{
    [Range(1, int.MaxValue)]
    public int DeviceId { get; set; }

    [Range(-1_000_000_000_000d, 1_000_000_000_000d)]
    public double Value { get; set; }

    [StringLength(16)]
    public string? Quality { get; set; }

    public DateTime? CollectedAtUtc { get; set; }

    [StringLength(64)]
    public string? SampleId { get; set; }
}

public sealed class TelemetryBatchRequest
{
    [Required]
    [MinLength(1, ErrorMessage = "至少提交一条采样数据")]
    [MaxLength(500, ErrorMessage = "单次最多提交 500 条采样数据")]
    public List<TelemetrySampleRequest> Samples { get; set; } = new();
}

public sealed record TelemetryBatchResponse(
    int Accepted,
    int Duplicates,
    int Rejected,
    int AlarmsCreated,
    IReadOnlyList<string> Errors);

public sealed record TelemetryDto(
    long Id,
    int DeviceId,
    string DeviceCode,
    string DeviceName,
    string Unit,
    double Value,
    string? Quality,
    DateTime CollectedAtUtc,
    DateTime ReceivedAtUtc);
