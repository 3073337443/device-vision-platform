using System.Text.Json;
using Microsoft.Extensions.Options;

namespace DeviceVision.Collector.Services;

/// <summary>
/// Durable FIFO buffer for telemetry samples that could not be uploaded (API down / network error).
/// Samples are written atomically to a JSON file so they survive process restarts.
/// </summary>
public sealed class FileOfflineQueue
{
    private readonly object _gate = new();
    private readonly string _filePath;
    private readonly int _maxSize;

    public FileOfflineQueue(IOptions<CollectorOptions> options, IHostEnvironment environment)
    {
        var value = options.Value;
        _filePath = Path.IsPathRooted(value.QueueFilePath)
            ? value.QueueFilePath
            : Path.Combine(environment.ContentRootPath, value.QueueFilePath);
        _maxSize = Math.Max(100, value.MaxQueueSize);
    }

    public string FilePath => _filePath;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return Load().Count;
            }
        }
    }

    public Task<List<TelemetrySample>> PeekAsync(int max, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(Load().Take(Math.Max(1, max)).ToList());
        }
    }

    public Task EnqueueAsync(IEnumerable<TelemetrySample> samples, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var list = Load();
            list.AddRange(samples);
            if (list.Count > _maxSize)
            {
                list.RemoveRange(0, list.Count - _maxSize);
            }
            Save(list);
        }
        return Task.CompletedTask;
    }

    public Task RemoveFirstAsync(int count, CancellationToken ct = default)
    {
        if (count <= 0) return Task.CompletedTask;
        lock (_gate)
        {
            var list = Load();
            list.RemoveRange(0, Math.Min(count, list.Count));
            Save(list);
        }
        return Task.CompletedTask;
    }

    private List<TelemetrySample> Load()
    {
        if (!File.Exists(_filePath)) return new List<TelemetrySample>();
        try
        {
            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<List<TelemetrySample>>(json) ?? new List<TelemetrySample>();
        }
        catch (JsonException)
        {
            // Corrupted queue file: keep a copy for diagnosis and start fresh rather than crash the worker.
            try { File.Move(_filePath, $"{_filePath}.corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}", overwrite: true); } catch { /* best effort */ }
            return new List<TelemetrySample>();
        }
    }

    private void Save(List<TelemetrySample> list)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = $"{_filePath}.tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(list));
        File.Move(tempPath, _filePath, overwrite: true);
    }
}
