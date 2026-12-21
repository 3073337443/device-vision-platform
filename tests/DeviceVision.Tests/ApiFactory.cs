using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace DeviceVision.Tests;

/// <summary>
/// Boots the real API pipeline (Program.cs) against a unique SQLite database per factory instance.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string AdminPassword = "Admin@12345";
    public const string OperatorPassword = "Operator@12345";
    public const string ViewerPassword = "Viewer@12345";
    public const string CollectorApiKey = "test-collector-api-key-0123456789";
    public const string JwtKey = "test-only-jwt-signing-key-0123456789abcdef";

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"devicevision-tests-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:Provider", "Sqlite");
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_dbPath}");
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("Jwt:Issuer", "DeviceVision");
        builder.UseSetting("Jwt:Audience", "DeviceVisionClients");
        builder.UseSetting("Collector:ApiKey", CollectorApiKey);
        builder.UseSetting("Seed:DemoData", "false");
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
        builder.UseSetting("Seed:OperatorPassword", OperatorPassword);
        builder.UseSetting("Seed:ViewerPassword", ViewerPassword);
        builder.UseSetting("RateLimit:LoginPermitPerMinute", "1000");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            try
            {
                var path = _dbPath + suffix;
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // best-effort cleanup
            }
        }
    }
}

internal static class TestAuth
{
    public static async Task<string> LoginAsync(HttpClient client, string userName, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { userName, password });
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("token").GetString()!;
    }

    public static HttpClient Authed(ApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static HttpClient Collector(ApiFactory factory, string? apiKey = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey ?? ApiFactory.CollectorApiKey);
        return client;
    }
}

internal static class TestData
{
    public static async Task<int> CreateGroupAsync(HttpClient admin, string? name = null)
    {
        var response = await admin.PostAsJsonAsync("/api/device-groups", new
        {
            name = name ?? "分组-" + Guid.NewGuid().ToString("N")[..6],
            description = "test group"
        });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("id").GetInt32();
    }

    public static async Task<(int GroupId, int DeviceId)> CreateDeviceAsync(
        HttpClient admin,
        string? code = null,
        string name = "测试设备",
        string unit = "MPa",
        double? warning = 10,
        double? critical = 20,
        bool enabled = true,
        int? groupId = null)
    {
        var gid = groupId ?? await CreateGroupAsync(admin);
        var response = await admin.PostAsJsonAsync("/api/devices", new
        {
            code = code ?? "DEV-" + Guid.NewGuid().ToString("N")[..8],
            name,
            groupId = gid,
            unit,
            warningThreshold = warning,
            criticalThreshold = critical,
            isEnabled = enabled
        });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (gid, body.GetProperty("id").GetInt32());
    }
}
