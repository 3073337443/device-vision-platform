using DeviceVision.Api.Domain;

namespace DeviceVision.Api.Contracts;

public static class DtoMappings
{
    public static UserDto ToDto(this User u) => new(
        u.Id, u.UserName, u.DisplayName, u.Role, u.IsActive, u.CreatedAtUtc, u.LastLoginAtUtc);

    public static AlarmDto ToDto(this Alarm a) => new(
        a.Id,
        a.DeviceId,
        a.Device?.Code ?? string.Empty,
        a.Device?.Name ?? string.Empty,
        a.Severity,
        a.Message,
        a.TriggerValue,
        a.Status,
        a.CreatedAtUtc,
        a.AcknowledgedAtUtc,
        a.AcknowledgedBy,
        a.ResolvedAtUtc,
        a.ResolvedBy);

    public static CommandDto ToDto(this DeviceCommand c) => new(
        c.Id,
        c.DeviceId,
        c.Device?.Code ?? string.Empty,
        c.Device?.Name ?? string.Empty,
        c.Type,
        c.PayloadJson,
        c.Status,
        c.CreatedBy,
        c.CreatedAtUtc,
        c.SentAtUtc,
        c.CompletedAtUtc,
        c.ResultMessage);

    public static InspectionDto ToDto(this InspectionRecord i) => new(
        i.Id,
        i.Station,
        i.ProductCode,
        i.BatchNo,
        i.Result,
        i.DefectType,
        i.Confidence,
        i.MeasuredWidthMm,
        i.MeasuredHeightMm,
        i.StandardWidthMm,
        i.ToleranceMm,
        i.DurationMs,
        i.ImagePath,
        i.Source,
        i.OperatorName,
        i.Notes,
        i.InspectedAtUtc,
        i.CreatedAtUtc);

    public static AuditLogDto ToDto(this AuditLog l) => new(
        l.Id, l.UserId, l.UserName, l.Action, l.EntityType, l.EntityId, l.Detail, l.IpAddress, l.CreatedAtUtc);
}
