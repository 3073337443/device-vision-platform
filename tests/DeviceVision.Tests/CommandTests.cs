using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace DeviceVision.Tests;

public sealed class CommandTests
{
    [Fact]
    public async Task Create_Command_Validates_Role_Type_Payload_And_Device_State()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        var operatorToken = await TestAuth.LoginAsync(anonymous, "operator", ApiFactory.OperatorPassword);
        var viewerToken = await TestAuth.LoginAsync(anonymous, "viewer", ApiFactory.ViewerPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        using var op = TestAuth.Authed(factory, operatorToken);
        using var viewer = TestAuth.Authed(factory, viewerToken);

        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "CMD-DEV-1", warning: null, critical: null);
        var (_, disabledDeviceId) = await TestData.CreateDeviceAsync(admin, code: "CMD-DEV-OFF", warning: null, critical: null, enabled: false);

        var viewerAttempt = await viewer.PostAsJsonAsync($"/api/devices/{deviceId}/commands", new { type = "reboot" });
        Assert.Equal(HttpStatusCode.Forbidden, viewerAttempt.StatusCode);

        var missingPayload = await op.PostAsJsonAsync($"/api/devices/{deviceId}/commands", new { type = "set_interval" });
        Assert.Equal(HttpStatusCode.BadRequest, missingPayload.StatusCode);

        var badType = await op.PostAsJsonAsync($"/api/devices/{deviceId}/commands", new { type = "format_disk" });
        Assert.Equal(HttpStatusCode.BadRequest, badType.StatusCode);

        var disabledDevice = await op.PostAsJsonAsync($"/api/devices/{disabledDeviceId}/commands", new { type = "reboot" });
        Assert.Equal(HttpStatusCode.BadRequest, disabledDevice.StatusCode);

        var created = await op.PostAsJsonAsync($"/api/devices/{deviceId}/commands", new
        {
            type = "set_interval",
            payload = new { intervalSeconds = 7 }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var command = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Pending", command.GetProperty("status").GetString());
        Assert.Equal("set_interval", command.GetProperty("type").GetString());
        Assert.Equal("operator", command.GetProperty("createdBy").GetString());
        Assert.Contains("intervalSeconds", command.GetProperty("payloadJson").GetString());
    }

    [Fact]
    public async Task Command_Full_Lifecycle_Collector_Next_And_Result_Report()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        var operatorToken = await TestAuth.LoginAsync(anonymous, "operator", ApiFactory.OperatorPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        using var op = TestAuth.Authed(factory, operatorToken);
        using var collector = TestAuth.Collector(factory);

        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "CMD-LIFE-1", warning: null, critical: null);

        var createResponse = await op.PostAsJsonAsync($"/api/devices/{deviceId}/commands", new
        {
            type = "set_interval",
            payload = new { intervalSeconds = 9 }
        });
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var commandId = created.GetProperty("id").GetInt64();

        var nextResponse = await collector.GetAsync($"/api/collector/devices/{deviceId}/commands/next");
        Assert.Equal(HttpStatusCode.OK, nextResponse.StatusCode);
        var next = await nextResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(commandId, next.GetProperty("id").GetInt64());
        Assert.Equal("set_interval", next.GetProperty("type").GetString());

        var noMore = await collector.GetAsync($"/api/collector/devices/{deviceId}/commands/next");
        Assert.Equal(HttpStatusCode.NoContent, noMore.StatusCode);

        var sent = await op.GetFromJsonAsync<JsonElement>($"/api/commands/{commandId}");
        Assert.Equal("Sent", sent.GetProperty("status").GetString());

        var report = await collector.PostAsJsonAsync($"/api/collector/commands/{commandId}/result", new
        {
            success = true,
            message = "采集间隔已设置为 9 秒"
        });
        Assert.Equal(HttpStatusCode.OK, report.StatusCode);
        var completed = await report.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Completed", completed.GetProperty("status").GetString());
        Assert.Equal("采集间隔已设置为 9 秒", completed.GetProperty("resultMessage").GetString());

        // Duplicate report is idempotent.
        var duplicateReport = await collector.PostAsJsonAsync($"/api/collector/commands/{commandId}/result", new
        {
            success = false,
            message = "late duplicate"
        });
        Assert.Equal(HttpStatusCode.OK, duplicateReport.StatusCode);
        var duplicateBody = await duplicateReport.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Completed", duplicateBody.GetProperty("status").GetString());

        // Reporting a Pending command (not yet dispatched) is rejected.
        var pendingResponse = await op.PostAsJsonAsync($"/api/devices/{deviceId}/commands", new { type = "reboot" });
        var pending = await pendingResponse.Content.ReadFromJsonAsync<JsonElement>();
        var pendingId = pending.GetProperty("id").GetInt64();
        var premature = await collector.PostAsJsonAsync($"/api/collector/commands/{pendingId}/result", new
        {
            success = true,
            message = "too early"
        });
        Assert.Equal(HttpStatusCode.Conflict, premature.StatusCode);
    }

    [Fact]
    public async Task Collector_Endpoints_Require_ApiKey()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();

        var noKey = await anonymous.GetAsync("/api/collector/devices");
        Assert.Equal(HttpStatusCode.Unauthorized, noKey.StatusCode);

        using var wrongKey = TestAuth.Collector(factory, "another-wrong-key-000000000000");
        var wrong = await wrongKey.GetAsync("/api/collector/devices");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        using var collector = TestAuth.Collector(factory);
        var ok = await collector.GetAsync("/api/collector/devices");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }
}
