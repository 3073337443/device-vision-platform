namespace DeviceVision.Api.Domain;

public class User
{
    public int Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Viewer;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? LastLoginAtUtc { get; set; }
}

public class DeviceGroup
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public List<Device> Devices { get; set; } = new();
}

public class Device
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int GroupId { get; set; }
    public DeviceGroup? Group { get; set; }
    public string? Model { get; set; }
    public string? Location { get; set; }
    public string Unit { get; set; } = string.Empty;
    public double? WarningThreshold { get; set; }
    public double? CriticalThreshold { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTime? LastSeenAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<TelemetryRecord> Telemetries { get; set; } = new();
    public List<Alarm> Alarms { get; set; } = new();
    public List<DeviceCommand> Commands { get; set; } = new();
}

public class TelemetryRecord
{
    public long Id { get; set; }
    public int DeviceId { get; set; }
    public Device? Device { get; set; }
    public double Value { get; set; }
    public string? Quality { get; set; }
    public string? SampleId { get; set; }
    public DateTime CollectedAtUtc { get; set; }
    public DateTime ReceivedAtUtc { get; set; }
}

public class Alarm
{
    public long Id { get; set; }
    public int DeviceId { get; set; }
    public Device? Device { get; set; }
    public AlarmSeverity Severity { get; set; }
    public string Message { get; set; } = string.Empty;
    public double TriggerValue { get; set; }
    public AlarmStatus Status { get; set; } = AlarmStatus.Open;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? AcknowledgedAtUtc { get; set; }
    public string? AcknowledgedBy { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
    public string? ResolvedBy { get; set; }
}

public class DeviceCommand
{
    public long Id { get; set; }
    public int DeviceId { get; set; }
    public Device? Device { get; set; }
    public string Type { get; set; } = string.Empty;
    public string? PayloadJson { get; set; }
    public CommandStatus Status { get; set; } = CommandStatus.Pending;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? SentAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string? ResultMessage { get; set; }
}

public class InspectionRecord
{
    public long Id { get; set; }
    public string Station { get; set; } = string.Empty;
    public string? ProductCode { get; set; }
    public string? BatchNo { get; set; }
    public InspectionResult Result { get; set; }
    public string? DefectType { get; set; }
    public double? Confidence { get; set; }
    public double? MeasuredWidthMm { get; set; }
    public double? MeasuredHeightMm { get; set; }
    public double? StandardWidthMm { get; set; }
    public double? ToleranceMm { get; set; }
    public int DurationMs { get; set; }
    public string? ImagePath { get; set; }
    public string? Source { get; set; }
    public string? OperatorName { get; set; }
    public string? Notes { get; set; }
    public DateTime InspectedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    public string? UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Detail { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
