namespace DeviceVision.Api.Domain;

public enum UserRole
{
    Viewer = 0,
    Operator = 1,
    Admin = 2
}

public enum AlarmSeverity
{
    Warning = 0,
    Critical = 1
}

public enum AlarmStatus
{
    Open = 0,
    Acknowledged = 1,
    Resolved = 2
}

public enum CommandStatus
{
    Pending = 0,
    Sent = 1,
    Completed = 2,
    Failed = 3
}

public enum InspectionResult
{
    NG = 0,
    OK = 1
}
