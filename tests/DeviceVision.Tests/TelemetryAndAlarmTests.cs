using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace DeviceVision.Tests;

public sealed class TelemetryAndAlarmTests
{
    [Fact]
    public async Task Telemetry_Batch_Requires_Valid_ApiKey()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();

        var noKey = await anonymous.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[] { new { deviceId = 1, value = 10.0 } }
        });
        Assert.Equal(HttpStatusCode.Unauthorized, noKey.StatusCode);

        using var wrongKey = TestAuth.Collector(factory, "wrong-api-key-0000000000000000");
        var badKey = await wrongKey.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[] { new { deviceId = 1, value = 10.0 } }
        });
        Assert.Equal(HttpStatusCode.Unauthorized, badKey.StatusCode);
    }

    [Fact]
    public async Task Batch_Ingest_Updates_Device_And_Creates_Alarm_Once()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        using var collector = TestAuth.Collector(factory);
        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "ALARM-DEV-1", name: "告警测试设备", warning: 10, critical: 20);

        var firstResponse = await collector.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[] { new { deviceId, value = 25.0, sampleId = "alarm-1" } }
        });
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var first = await firstResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, first.GetProperty("accepted").GetInt32());
        Assert.Equal(1, first.GetProperty("alarmsCreated").GetInt32());

        var secondResponse = await collector.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[] { new { deviceId, value = 26.0, sampleId = "alarm-2" } }
        });
        var second = await secondResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, second.GetProperty("accepted").GetInt32());
        Assert.Equal(0, second.GetProperty("alarmsCreated").GetInt32());

        var alarmsResponse = await admin.GetAsync($"/api/alarms?deviceId={deviceId}&status=Open");
        var alarms = await alarmsResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, alarms.GetProperty("total").GetInt32());
        var alarm = alarms.GetProperty("items")[0];
        Assert.Equal("Critical", alarm.GetProperty("severity").GetString());
        Assert.Equal("ALARM-DEV-1", alarm.GetProperty("deviceCode").GetString());
        Assert.Equal(25.0, alarm.GetProperty("triggerValue").GetDouble());

        var deviceResponse = await admin.GetAsync($"/api/devices/{deviceId}");
        var device = await deviceResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Online", device.GetProperty("status").GetString());
        Assert.Equal(26.0, device.GetProperty("latestValue").GetDouble());
    }

    [Fact]
    public async Task Batch_Duplicate_SampleId_Is_Idempotent()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        using var collector = TestAuth.Collector(factory);
        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "DUP-DEV-1", warning: null, critical: null);

        var firstResponse = await collector.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[]
            {
                new { deviceId, value = 5.0, sampleId = "dup-1" },
                new { deviceId, value = 5.0, sampleId = "dup-1" }
            }
        });
        var first = await firstResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, first.GetProperty("accepted").GetInt32());
        Assert.Equal(1, first.GetProperty("duplicates").GetInt32());

        var retryResponse = await collector.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[] { new { deviceId, value = 5.0, sampleId = "dup-1" } }
        });
        var retry = await retryResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, retry.GetProperty("accepted").GetInt32());
        Assert.Equal(1, retry.GetProperty("duplicates").GetInt32());

        var telemetryResponse = await admin.GetAsync($"/api/telemetry?deviceId={deviceId}");
        var telemetry = await telemetryResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, telemetry.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Batch_Rejects_Unknown_Device_And_Future_Timestamps()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        using var collector = TestAuth.Collector(factory);
        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "REJECT-DEV-1", warning: null, critical: null);

        var response = await collector.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[]
            {
                new { deviceId = 999999, value = 1.0, collectedAtUtc = (DateTime?)null, sampleId = "reject-1" },
                new { deviceId, value = 1.0, collectedAtUtc = (DateTime?)DateTime.UtcNow.AddHours(1), sampleId = "reject-2" },
                new { deviceId, value = 1.0, collectedAtUtc = (DateTime?)null, sampleId = "reject-3" }
            }
        });

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, body.GetProperty("accepted").GetInt32());
        Assert.Equal(2, body.GetProperty("rejected").GetInt32());
        Assert.Equal(2, body.GetProperty("errors").GetArrayLength());
    }

    [Fact]
    public async Task Alarm_Ack_And_Resolve_Flow_Enforces_Roles_And_State()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        var operatorToken = await TestAuth.LoginAsync(anonymous, "operator", ApiFactory.OperatorPassword);
        var viewerToken = await TestAuth.LoginAsync(anonymous, "viewer", ApiFactory.ViewerPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        using var op = TestAuth.Authed(factory, operatorToken);
        using var viewer = TestAuth.Authed(factory, viewerToken);
        using var collector = TestAuth.Collector(factory);

        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "ACK-DEV-1", warning: 10, critical: 20);
        await collector.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[] { new { deviceId, value = 12.0, sampleId = "ack-1" } }
        });

        var alarmsResponse = await admin.GetAsync($"/api/alarms?deviceId={deviceId}&status=Open");
        var alarms = await alarmsResponse.Content.ReadFromJsonAsync<JsonElement>();
        var alarm = alarms.GetProperty("items")[0];
        var alarmId = alarm.GetProperty("id").GetInt64();
        Assert.Equal("Warning", alarm.GetProperty("severity").GetString());

        var viewerAck = await viewer.PostAsync($"/api/alarms/{alarmId}/ack", null);
        Assert.Equal(HttpStatusCode.Forbidden, viewerAck.StatusCode);

        var ackResponse = await op.PostAsync($"/api/alarms/{alarmId}/ack", null);
        Assert.Equal(HttpStatusCode.OK, ackResponse.StatusCode);
        var acked = await ackResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Acknowledged", acked.GetProperty("status").GetString());
        Assert.Equal("operator", acked.GetProperty("acknowledgedBy").GetString());

        var resolveResponse = await op.PostAsync($"/api/alarms/{alarmId}/resolve", null);
        Assert.Equal(HttpStatusCode.OK, resolveResponse.StatusCode);
        var resolved = await resolveResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Resolved", resolved.GetProperty("status").GetString());
        Assert.Equal("operator", resolved.GetProperty("resolvedBy").GetString());

        var ackResolved = await op.PostAsync($"/api/alarms/{alarmId}/ack", null);
        Assert.Equal(HttpStatusCode.Conflict, ackResolved.StatusCode);

        var resolveAgain = await op.PostAsync($"/api/alarms/{alarmId}/resolve", null);
        Assert.Equal(HttpStatusCode.OK, resolveAgain.StatusCode);
    }

    [Fact]
    public async Task Telemetry_Query_And_Latest_Endpoint_Return_Newest_First()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        using var collector = TestAuth.Collector(factory);
        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "QUERY-DEV-1", warning: null, critical: null);

        var now = DateTime.UtcNow;
        var post = await collector.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[]
            {
                new { deviceId, value = 1.0, collectedAtUtc = now.AddMinutes(-3), sampleId = "q-1" },
                new { deviceId, value = 2.0, collectedAtUtc = now.AddMinutes(-2), sampleId = "q-2" },
                new { deviceId, value = 3.0, collectedAtUtc = now.AddMinutes(-1), sampleId = "q-3" }
            }
        });
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);

        var pageResponse = await admin.GetAsync($"/api/telemetry?deviceId={deviceId}&page=1&pageSize=2");
        var page = await pageResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, page.GetProperty("total").GetInt32());
        Assert.Equal(2, page.GetProperty("items").GetArrayLength());
        Assert.Equal(3.0, page.GetProperty("items")[0].GetProperty("value").GetDouble());
        Assert.Equal(2.0, page.GetProperty("items")[1].GetProperty("value").GetDouble());

        var latestResponse = await admin.GetAsync($"/api/devices/{deviceId}/telemetry/latest?limit=2");
        var latest = await latestResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, latest.GetArrayLength());
        Assert.Equal(3.0, latest[0].GetProperty("value").GetDouble());
        Assert.Equal("QUERY-DEV-1", latest[0].GetProperty("deviceCode").GetString());

        var invalidRange = await admin.GetAsync("/api/telemetry?fromUtc=2026-12-21T10:00:00Z&toUtc=2026-12-21T09:00:00Z");
        Assert.Equal(HttpStatusCode.BadRequest, invalidRange.StatusCode);
    }
}
