using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace DeviceVision.Tests;

public sealed class InspectionAndDashboardTests
{
    [Fact]
    public async Task Inspection_Create_Query_And_Stats_Work()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var operatorToken = await TestAuth.LoginAsync(anonymous, "operator", ApiFactory.OperatorPassword);
        var viewerToken = await TestAuth.LoginAsync(anonymous, "viewer", ApiFactory.ViewerPassword);
        using var op = TestAuth.Authed(factory, operatorToken);
        using var viewer = TestAuth.Authed(factory, viewerToken);

        var viewerPost = await viewer.PostAsJsonAsync("/api/inspections", new { station = "视觉工位-A", result = "OK", durationMs = 20 });
        Assert.Equal(HttpStatusCode.Forbidden, viewerPost.StatusCode);

        var okResponse = await op.PostAsJsonAsync("/api/inspections", new
        {
            station = "视觉工位-A",
            productCode = "PRD-1001",
            batchNo = "B001",
            result = "OK",
            confidence = 0.98,
            measuredWidthMm = 30.01,
            standardWidthMm = 30.0,
            toleranceMm = 0.1,
            durationMs = 25,
            source = "Vision"
        });
        Assert.Equal(HttpStatusCode.Created, okResponse.StatusCode);
        var okRecord = await okResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("OK", okRecord.GetProperty("result").GetString());
        Assert.Equal("operator", okRecord.GetProperty("operatorName").GetString());

        var ngResponse = await op.PostAsJsonAsync("/api/inspections", new
        {
            station = "视觉工位-A",
            result = "NG",
            defectType = "表面划痕",
            measuredWidthMm = 30.4,
            durationMs = 31,
            source = "Vision"
        });
        Assert.Equal(HttpStatusCode.Created, ngResponse.StatusCode);

        // NG without defect type is normalized to 未分类.
        var ngNoType = await op.PostAsJsonAsync("/api/inspections", new
        {
            station = "视觉工位-B",
            result = "NG",
            durationMs = 29
        });
        Assert.Equal(HttpStatusCode.Created, ngNoType.StatusCode);
        var ngNoTypeBody = await ngNoType.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("未分类", ngNoTypeBody.GetProperty("defectType").GetString());

        var listResponse = await op.GetAsync("/api/inspections?result=NG");
        var list = await listResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, list.GetProperty("total").GetInt32());

        var statsResponse = await op.GetAsync("/api/inspections/stats?days=7");
        var stats = await statsResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, stats.GetProperty("total").GetInt32());
        Assert.Equal(1, stats.GetProperty("ok").GetInt32());
        Assert.Equal(2, stats.GetProperty("ng").GetInt32());
        Assert.Equal(33.33, stats.GetProperty("yieldRate").GetDouble(), 2);
        Assert.Equal(7, stats.GetProperty("daily").GetArrayLength());

        var defects = stats.GetProperty("defects").EnumerateArray()
            .Select(d => d.GetProperty("defectType").GetString())
            .ToList();
        Assert.Contains("表面划痕", defects);
        Assert.Contains("未分类", defects);

        var badConfidence = await op.PostAsJsonAsync("/api/inspections", new
        {
            station = "视觉工位-A",
            result = "OK",
            confidence = 2.0,
            durationMs = 20
        });
        Assert.Equal(HttpStatusCode.BadRequest, badConfidence.StatusCode);

        var future = await op.PostAsJsonAsync("/api/inspections", new
        {
            station = "视觉工位-A",
            result = "OK",
            durationMs = 20,
            inspectedAtUtc = DateTime.UtcNow.AddHours(2)
        });
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
    }

    [Fact]
    public async Task Dashboard_Summary_Returns_Expected_Shape_After_Data_Exists()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        var operatorToken = await TestAuth.LoginAsync(anonymous, "operator", ApiFactory.OperatorPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        using var op = TestAuth.Authed(factory, operatorToken);
        using var collector = TestAuth.Collector(factory);

        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "DASH-DEV-1", warning: 10, critical: 20);
        await collector.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[] { new { deviceId, value = 25.0, sampleId = "dash-1" } }
        });
        await op.PostAsJsonAsync("/api/inspections", new
        {
            station = "视觉工位-A",
            result = "OK",
            durationMs = 22,
            source = "Vision"
        });

        var response = await op.GetAsync("/api/dashboard/summary");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(1, body.GetProperty("deviceTotal").GetInt32());
        Assert.Equal(1, body.GetProperty("deviceOnline").GetInt32());
        Assert.Equal(1, body.GetProperty("alarmsOpen").GetInt32());
        Assert.True(body.GetProperty("telemetryLast24h").GetInt64() >= 1);
        Assert.Equal(1, body.GetProperty("inspectionsTodayTotal").GetInt32());
        Assert.Equal(100.0, body.GetProperty("inspectionsTodayYieldRate").GetDouble(), 1);
        Assert.Equal(7, body.GetProperty("dailyTrend").GetArrayLength());
        Assert.True(body.GetProperty("recentAlarms").GetArrayLength() >= 1);
        Assert.True(body.GetProperty("recentInspections").GetArrayLength() >= 1);
    }

    [Fact]
    public async Task Audit_Logs_Record_Operations_And_Are_Admin_Only()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        var operatorToken = await TestAuth.LoginAsync(anonymous, "operator", ApiFactory.OperatorPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        using var op = TestAuth.Authed(factory, operatorToken);

        await TestData.CreateDeviceAsync(admin, code: "AUDIT-DEV-1");

        var adminResponse = await admin.GetAsync("/api/audit-logs?action=device.create");
        Assert.Equal(HttpStatusCode.OK, adminResponse.StatusCode);
        var body = await adminResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("total").GetInt32() >= 1);
        var first = body.GetProperty("items")[0];
        Assert.Equal("device.create", first.GetProperty("action").GetString());
        Assert.Equal("admin", first.GetProperty("userName").GetString());

        var operatorResponse = await op.GetAsync("/api/audit-logs");
        Assert.Equal(HttpStatusCode.Forbidden, operatorResponse.StatusCode);
    }
}
