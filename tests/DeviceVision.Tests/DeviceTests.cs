using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace DeviceVision.Tests;

public sealed class DeviceTests
{
    [Fact]
    public async Task Create_Group_And_Device_Then_Query_By_Group()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var token = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, token);

        var groupId = await TestData.CreateGroupAsync(admin, "注塑车间");
        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "IM-99-TEMP", name: "注塑机 99# 温度", unit: "℃", warning: 180, critical: 200, groupId: groupId);

        var list = await admin.GetAsync($"/api/devices?groupId={groupId}");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var body = await list.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, body.GetProperty("total").GetInt32());
        var device = body.GetProperty("items")[0];
        Assert.Equal(deviceId, device.GetProperty("id").GetInt32());
        Assert.Equal("Offline", device.GetProperty("status").GetString());
        Assert.Equal("注塑车间", device.GetProperty("groupName").GetString());

        // Duplicate code (case-insensitive) is rejected.
        var duplicate = await admin.PostAsJsonAsync("/api/devices", new
        {
            code = "im-99-temp",
            name = "重复设备",
            groupId,
            unit = "℃"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        // Critical threshold below warning threshold is rejected.
        var invalidThresholds = await admin.PostAsJsonAsync("/api/devices", new
        {
            code = "IM-98-TEMP",
            name = "阈值错误设备",
            groupId,
            unit = "℃",
            warningThreshold = 200,
            criticalThreshold = 180
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidThresholds.StatusCode);
    }

    [Fact]
    public async Task Update_Device_To_Disabled_Changes_Status_And_Filter()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var token = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, token);
        var (groupId, deviceId) = await TestData.CreateDeviceAsync(admin, code: "DEV-DISABLE-1");

        var update = await admin.PutAsJsonAsync($"/api/devices/{deviceId}", new
        {
            code = "DEV-DISABLE-1",
            name = "停用测试设备",
            groupId,
            unit = "MPa",
            warningThreshold = 10,
            criticalThreshold = 20,
            isEnabled = false
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Disabled", updated.GetProperty("status").GetString());
        Assert.False(updated.GetProperty("isEnabled").GetBoolean());

        var filtered = await admin.GetAsync("/api/devices?status=disabled");
        var body = await filtered.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, body.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Delete_Device_With_History_Returns_409_And_Empty_Device_Deletes()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var token = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, token);
        using var collector = TestAuth.Collector(factory);

        var (groupId, deviceId) = await TestData.CreateDeviceAsync(admin, code: "DEV-HISTORY-1");
        var batch = await collector.PostAsJsonAsync("/api/telemetry/batch", new
        {
            samples = new[] { new { deviceId, value = 15.0, sampleId = "history-1" } }
        });
        Assert.Equal(HttpStatusCode.OK, batch.StatusCode);

        var deleteWithHistory = await admin.DeleteAsync($"/api/devices/{deviceId}");
        Assert.Equal(HttpStatusCode.Conflict, deleteWithHistory.StatusCode);

        var deleteGroupWithDevice = await admin.DeleteAsync($"/api/device-groups/{groupId}");
        Assert.Equal(HttpStatusCode.Conflict, deleteGroupWithDevice.StatusCode);

        var (emptyGroupId, emptyDeviceId) = await TestData.CreateDeviceAsync(admin, code: "DEV-EMPTY-1");
        var deleteEmpty = await admin.DeleteAsync($"/api/devices/{emptyDeviceId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteEmpty.StatusCode);

        var deleteEmptyGroup = await admin.DeleteAsync($"/api/device-groups/{emptyGroupId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteEmptyGroup.StatusCode);
    }

    [Fact]
    public async Task Pagination_And_Keyword_Filter_Work()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var token = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, token);
        var groupId = await TestData.CreateGroupAsync(admin, "分页测试组");

        await TestData.CreateDeviceAsync(admin, code: "PG-DEV-01", name: "分页设备一", groupId: groupId);
        await TestData.CreateDeviceAsync(admin, code: "PG-DEV-02", name: "分页设备二", groupId: groupId);
        await TestData.CreateDeviceAsync(admin, code: "OTHER-03", name: "其他设备", groupId: groupId);

        var page1 = await admin.GetAsync("/api/devices?page=1&pageSize=2");
        var page1Body = await page1.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, page1Body.GetProperty("total").GetInt32());
        Assert.Equal(2, page1Body.GetProperty("items").GetArrayLength());
        Assert.Equal(2, page1Body.GetProperty("totalPages").GetInt32());

        var keyword = await admin.GetAsync("/api/devices?keyword=PG-DEV&pageSize=50");
        var keywordBody = await keyword.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, keywordBody.GetProperty("total").GetInt32());

        var invalidStatus = await admin.GetAsync("/api/devices?status=unknown");
        Assert.Equal(HttpStatusCode.BadRequest, invalidStatus.StatusCode);
    }
}
