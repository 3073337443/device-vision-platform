using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace DeviceVision.Vision.Core.Api;

public sealed class InspectionUploadRequest
{
    public string Station { get; set; } = "视觉工位-A";
    public string? ProductCode { get; set; }
    public string? BatchNo { get; set; }
    public string Result { get; set; } = "OK";
    public string? DefectType { get; set; }
    public double? Confidence { get; set; }
    public double? MeasuredWidthMm { get; set; }
    public double? MeasuredHeightMm { get; set; }
    public double? StandardWidthMm { get; set; }
    public double? ToleranceMm { get; set; }
    public int DurationMs { get; set; }
    public string? ImagePath { get; set; }
    public string? Source { get; set; } = "Vision";
    public string? Notes { get; set; }
    public DateTime? InspectedAtUtc { get; set; }
}

public sealed record LoginResult(string Token, string DisplayName, string Role);

public sealed record UploadResult(bool Success, long? Id, int StatusCode, string Message, bool Retryable);

public sealed class VisionApiException : Exception
{
    public int StatusCode { get; }

    public VisionApiException(string message, int statusCode) : base(message)
    {
        StatusCode = statusCode;
    }
}

/// <summary>HTTP client for the vision workstation: operator login and inspection upload.</summary>
public sealed class InspectionApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;

    public InspectionApiClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<LoginResult> LoginAsync(string userName, string password, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/auth/login", new { userName, password }, JsonOptions, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new VisionApiException(await ReadErrorAsync(response, ct), (int)response.StatusCode);
        }

        var payload = await response.Content.ReadFromJsonAsync<LoginResponseDto>(JsonOptions, ct)
                      ?? throw new VisionApiException("登录响应为空。", 500);

        return new LoginResult(
            payload.Token,
            payload.User?.DisplayName ?? userName,
            payload.User?.Role ?? string.Empty);
    }

    public async Task<UploadResult> UploadInspectionAsync(
        string token,
        InspectionUploadRequest request,
        CancellationToken ct = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "api/inspections")
        {
            Content = JsonContent.Create(request, options: JsonOptions)
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(message, ct);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        {
            return new UploadResult(false, null, 0, $"网络不可用：{ex.Message}", true);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Created)
            {
                var created = await response.Content.ReadFromJsonAsync<InspectionCreatedDto>(JsonOptions, ct);
                return new UploadResult(true, created?.Id, 201, "上传成功", false);
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return new UploadResult(false, null, 401, "登录已过期，请重新登录", false);
            }

            if ((int)response.StatusCode is >= 400 and < 500)
            {
                return new UploadResult(false, null, (int)response.StatusCode, await ReadErrorAsync(response, ct), false);
            }

            return new UploadResult(false, null, (int)response.StatusCode, $"服务器错误（HTTP {(int)response.StatusCode}）", true);
        }
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemDto>(JsonOptions, ct);
            return problem?.Detail ?? problem?.Title ?? $"请求失败（HTTP {(int)response.StatusCode}）";
        }
        catch
        {
            return $"请求失败（HTTP {(int)response.StatusCode}）";
        }
    }

    private sealed class LoginResponseDto
    {
        public string Token { get; set; } = string.Empty;
        public UserDto? User { get; set; }
    }

    private sealed class UserDto
    {
        public string DisplayName { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }

    private sealed class InspectionCreatedDto
    {
        public long Id { get; set; }
    }

    private sealed class ProblemDto
    {
        public string? Title { get; set; }
        public string? Detail { get; set; }
    }
}
