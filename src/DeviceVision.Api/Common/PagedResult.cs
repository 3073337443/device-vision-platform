namespace DeviceVision.Api.Common;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(Total / (double)PageSize);
}

public sealed class MonitoringOptions
{
    public const string SectionName = "Monitoring";

    public int OfflineAfterSeconds { get; set; } = 120;
}
