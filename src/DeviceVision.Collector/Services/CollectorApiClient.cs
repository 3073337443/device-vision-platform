using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace DeviceVision.Collector.Services;

/// <summary>
/// HTTP client for collector-facing API endpoints. Authenticates with the X-Api-Key header.
/// </summary>
public sealed class CollectorApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;

    public CollectorApiClient(HttpClient http, IOptions<CollectorOptions> options)
    {
        _http = http;
        var value = options.Value;
        if (_http.BaseAddress is null)
        {
            _http.BaseAddress = new Uri(value.ApiBaseUrl.TrimEnd('/') + "/");
        }
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(2, value.RequestTimeoutSeconds));
        if (!_http.DefaultRequestHeaders.Contains("X-Api-Key"))
        {
            _http.DefaultRequestHeaders.Add("X-Api-Key", value.ApiKey);
        }
    }

    public async Task<List<CollectorDevice>> GetDevicesAsync(CancellationToken ct = default)
    {
        using var response = await _http.GetAsync("api/collector/devices", ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<List<CollectorDevice>>(JsonOptions, ct) ?? new List<CollectorDevice>();
    }

    public async Task<(bool Success, TelemetryBatchResult? Result)> SendTelemetryAsync(
        IReadOnlyList<TelemetrySample> samples,
        CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync(
            "api/telemetry/batch",
            new TelemetryBatchDto { Samples = samples.ToList() },
            JsonOptions,
            ct);

        if (response.IsSuccessStatusCode)
        {
            var result = await response.Content.ReadFromJsonAsync<TelemetryBatchResult>(JsonOptions, ct);
            return (true, result);
        }

        // A 4xx means the payload itself is invalid; retrying forever would poison the queue.
        if ((int)response.StatusCode is >= 400 and < 500)
        {
            return (true, new TelemetryBatchResult { Rejected = samples.Count });
        }

        return (false, null);
    }

    public async Task<CollectorCommand?> GetNextCommandAsync(int deviceId, CancellationToken ct = default)
    {
        using var response = await _http.GetAsync($"api/collector/devices/{deviceId}/commands/next", ct);
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return null;
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<CollectorCommand>(JsonOptions, ct);
    }

    public async Task<bool> ReportCommandResultAsync(long commandId, bool success, string? message, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync(
            $"api/collector/commands/{commandId}/result",
            new { success, message },
            JsonOptions,
            ct);
        return response.IsSuccessStatusCode;
    }
}
