using System.Text.Json;
using Microsoft.Extensions.Options;

namespace DeviceVision.Collector.Services;

/// <summary>
/// Core collection loop logic, separated from the hosted service so it can be driven by tests.
/// </summary>
public sealed class CollectorEngine
{
    private readonly CollectorApiClient _api;
    private readonly SimulatedSignalGenerator _generator;
    private readonly FileOfflineQueue _queue;
    private readonly CollectorOptions _options;
    private readonly ILogger<CollectorEngine> _logger;

    private readonly Dictionary<int, DeviceRuntime> _runtime = new();
    private readonly List<TelemetrySample> _pending = new();
    private readonly List<(long CommandId, bool Success, string Message)> _unreportedResults = new();
    private List<CollectorDevice> _devices = new();
    private int _sequence;

    public CollectorEngine(
        CollectorApiClient api,
        SimulatedSignalGenerator generator,
        FileOfflineQueue queue,
        IOptions<CollectorOptions> options,
        ILogger<CollectorEngine> logger)
    {
        _api = api;
        _generator = generator;
        _queue = queue;
        _options = options.Value;
        _logger = logger;
    }

    public int DeviceCount => _devices.Count;
    public int PendingSampleCount => _pending.Count;
    public int QueuedSampleCount => _queue.Count;

    public async Task RefreshDevicesAsync(CancellationToken ct = default)
    {
        var devices = await _api.GetDevicesAsync(ct);
        _devices = devices;

        foreach (var device in devices)
        {
            _ = GetRuntime(device);
        }

        foreach (var staleId in _runtime.Keys.Where(id => devices.All(d => d.Id != id)).ToList())
        {
            _runtime.Remove(staleId);
        }
    }

    public async Task RunCycleAsync(CancellationToken ct = default)
    {
        if (_devices.Count == 0)
        {
            await RefreshDevicesAsync(ct);
        }

        await FlushUnreportedCommandResultsAsync(ct);
        await FlushOfflineQueueAsync(ct);

        var now = DateTime.UtcNow;
        foreach (var device in _devices)
        {
            var runtime = GetRuntime(device);
            var due = runtime.LastSampleAt == DateTime.MinValue ||
                      (now - runtime.LastSampleAt).TotalSeconds >= runtime.IntervalSeconds;
            if (!due) continue;

            runtime.LastSampleAt = now;
            runtime.Tick++;
            var value = _generator.NextValue(device, now, runtime.Tick, runtime.CalibrationOffset);

            _pending.Add(new TelemetrySample
            {
                DeviceId = device.Id,
                Value = value,
                Quality = "good",
                CollectedAtUtc = now,
                SampleId = $"{device.Code}-{now:yyyyMMddHHmmssfff}-{Interlocked.Increment(ref _sequence)}"
            });
        }

        await FlushPendingAsync(ct);

        foreach (var device in _devices)
        {
            await PollCommandAsync(device, ct);
        }
    }

    private DeviceRuntime GetRuntime(CollectorDevice device)
    {
        if (!_runtime.TryGetValue(device.Id, out var runtime))
        {
            runtime = new DeviceRuntime
            {
                IntervalSeconds = Math.Max(1, _options.DefaultIntervalSeconds)
            };
            _runtime[device.Id] = runtime;
        }
        return runtime;
    }

    private async Task FlushPendingAsync(CancellationToken ct)
    {
        if (_pending.Count == 0) return;

        var batchSize = Math.Max(1, _options.BatchSize);
        var batch = _pending.Take(batchSize).ToList();
        try
        {
            var (success, result) = await _api.SendTelemetryAsync(batch, ct);
            if (success)
            {
                _pending.RemoveRange(0, batch.Count);
                if (result is not null && (result.Rejected > 0 || result.AlarmsCreated > 0))
                {
                    _logger.LogInformation(
                        "Telemetry batch processed: accepted={Accepted}, duplicates={Duplicates}, rejected={Rejected}, alarmsCreated={Alarms}",
                        result.Accepted, result.Duplicates, result.Rejected, result.AlarmsCreated);
                }
            }
            else
            {
                await MovePendingToQueueAsync();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Telemetry upload failed; buffering {Count} samples for retry.", _pending.Count);
            await MovePendingToQueueAsync();
        }
    }

    private async Task MovePendingToQueueAsync()
    {
        if (_pending.Count == 0) return;
        await _queue.EnqueueAsync(_pending, CancellationToken.None);
        _pending.Clear();
    }

    private async Task FlushOfflineQueueAsync(CancellationToken ct)
    {
        if (_queue.Count == 0) return;

        var batchSize = Math.Max(1, _options.BatchSize);
        var batch = await _queue.PeekAsync(batchSize, ct);
        if (batch.Count == 0) return;

        try
        {
            var (success, _) = await _api.SendTelemetryAsync(batch, ct);
            if (success)
            {
                await _queue.RemoveFirstAsync(batch.Count, ct);
                _logger.LogInformation("Flushed {Count} buffered samples from offline queue.", batch.Count);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning("Offline queue flush failed: {Message}", ex.Message);
        }
    }

    private async Task PollCommandAsync(CollectorDevice device, CancellationToken ct)
    {
        CollectorCommand? command;
        try
        {
            command = await _api.GetNextCommandAsync(device.Id, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning("Command poll failed for device {Code}: {Message}", device.Code, ex.Message);
            return;
        }

        if (command is null) return;

        var (success, message) = ExecuteCommand(device, command);
        _logger.LogInformation(
            "Executed command #{CommandId} ({Type}) for device {Code}: success={Success}, message={Message}",
            command.Id, command.Type, device.Code, success, message);

        try
        {
            var reported = await _api.ReportCommandResultAsync(command.Id, success, message, ct);
            if (!reported)
            {
                _unreportedResults.Add((command.Id, success, message));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning("Failed to report command #{CommandId} result: {Message}", command.Id, ex.Message);
            _unreportedResults.Add((command.Id, success, message));
        }
    }

    private async Task FlushUnreportedCommandResultsAsync(CancellationToken ct)
    {
        if (_unreportedResults.Count == 0) return;

        foreach (var item in _unreportedResults.ToList())
        {
            try
            {
                if (await _api.ReportCommandResultAsync(item.CommandId, item.Success, item.Message, ct))
                {
                    _unreportedResults.Remove(item);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogDebug("Retry of command #{CommandId} result report failed: {Message}", item.CommandId, ex.Message);
                break;
            }
        }
    }

    private (bool Success, string Message) ExecuteCommand(CollectorDevice device, CollectorCommand command)
    {
        var runtime = GetRuntime(device);
        switch (command.Type.Trim().ToLowerInvariant())
        {
            case "set_interval":
                try
                {
                    using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(command.PayloadJson) ? "{}" : command.PayloadJson);
                    if (document.RootElement.ValueKind == JsonValueKind.Object &&
                        document.RootElement.TryGetProperty("intervalSeconds", out var element) &&
                        element.ValueKind == JsonValueKind.Number &&
                        element.TryGetInt32(out var seconds) &&
                        seconds is >= 1 and <= 3600)
                    {
                        runtime.IntervalSeconds = seconds;
                        return (true, $"采集间隔已设置为 {seconds} 秒");
                    }
                }
                catch (JsonException)
                {
                    // fall through to failure result
                }
                return (false, "无效的 intervalSeconds 参数（应为 1–3600 的整数）");

            case "calibrate":
                runtime.CalibrationOffset = 0;
                runtime.Tick = 0;
                return (true, "已完成零点校准");

            case "reboot":
                runtime.IntervalSeconds = Math.Max(1, _options.DefaultIntervalSeconds);
                runtime.CalibrationOffset = 0;
                runtime.LastSampleAt = DateTime.MinValue;
                return (true, "模拟设备已重启，恢复默认采集参数");

            default:
                return (false, $"不支持的指令类型：{command.Type}");
        }
    }

    private sealed class DeviceRuntime
    {
        public int IntervalSeconds { get; set; }
        public DateTime LastSampleAt { get; set; } = DateTime.MinValue;
        public double CalibrationOffset { get; set; }
        public int Tick { get; set; }
    }
}
