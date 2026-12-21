using System.Text.Json;

namespace DeviceVision.Vision.Core.Api;

/// <summary>
/// Durable JSON queue for inspection results that could not be uploaded because the API or
/// network was unavailable. The workstation retries queued items on the next upload attempt.
/// </summary>
public sealed class PendingUploadQueue
{
    private readonly object _gate = new();
    private readonly string _filePath;
    private readonly int _maxSize;

    public PendingUploadQueue(string filePath, int maxSize = 1000)
    {
        _filePath = filePath;
        _maxSize = Math.Max(10, maxSize);
    }

    public string FilePath => _filePath;

    public int Count
    {
        get
        {
            lock (_gate) return Load().Count;
        }
    }

    public Task<List<InspectionUploadRequest>> PeekAsync(int max, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(Load().Take(Math.Max(1, max)).ToList());
        }
    }

    public Task EnqueueAsync(InspectionUploadRequest request, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var list = Load();
            list.Add(request);
            if (list.Count > _maxSize) list.RemoveRange(0, list.Count - _maxSize);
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

    private List<InspectionUploadRequest> Load()
    {
        if (!File.Exists(_filePath)) return new List<InspectionUploadRequest>();
        try
        {
            return JsonSerializer.Deserialize<List<InspectionUploadRequest>>(File.ReadAllText(_filePath))
                   ?? new List<InspectionUploadRequest>();
        }
        catch (JsonException)
        {
            return new List<InspectionUploadRequest>();
        }
    }

    private void Save(List<InspectionUploadRequest> list)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temp = $"{_filePath}.tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(list));
        File.Move(temp, _filePath, overwrite: true);
    }
}
