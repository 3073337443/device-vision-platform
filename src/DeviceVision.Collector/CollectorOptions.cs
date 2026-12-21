namespace DeviceVision.Collector;

public sealed class CollectorOptions
{
    public const string SectionName = "Collector";

    public string ApiBaseUrl { get; set; } = "http://localhost:8080";
    public string ApiKey { get; set; } = string.Empty;
    public int TickSeconds { get; set; } = 3;
    public int DefaultIntervalSeconds { get; set; } = 5;
    public int BatchSize { get; set; } = 100;
    public string QueueFilePath { get; set; } = "data/offline-queue.json";
    public int MaxQueueSize { get; set; } = 5000;
    public int RequestTimeoutSeconds { get; set; } = 10;
}

public sealed class CollectorDevice
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int GroupId { get; set; }
    public string Unit { get; set; } = string.Empty;
    public double? WarningThreshold { get; set; }
    public double? CriticalThreshold { get; set; }
}

public sealed class TelemetrySample
{
    public int DeviceId { get; set; }
    public double Value { get; set; }
    public string? Quality { get; set; }
    public DateTime CollectedAtUtc { get; set; }
    public string? SampleId { get; set; }
}

public sealed class TelemetryBatchDto
{
    public List<TelemetrySample> Samples { get; set; } = new();
}

public sealed class TelemetryBatchResult
{
    public int Accepted { get; set; }
    public int Duplicates { get; set; }
    public int Rejected { get; set; }
    public int AlarmsCreated { get; set; }
}

public sealed class CollectorCommand
{
    public long Id { get; set; }
    public int DeviceId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string? PayloadJson { get; set; }
}
