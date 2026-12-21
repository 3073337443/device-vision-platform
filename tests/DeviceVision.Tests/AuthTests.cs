using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace DeviceVision.Tests;

public sealed class AuthTests
{
    [Fact]
    public async Task Login_With_Admin_Returns_Token_And_Me_Works()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();

        var token = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        Assert.False(string.IsNullOrWhiteSpace(token));

        using var client = TestAuth.Authed(factory, token);
        var response = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("admin", body.GetProperty("userName").GetString());
        Assert.Equal("Admin", body.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Login_With_Wrong_Password_Returns_401_ProblemDetails()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { userName = "admin", password = "wrong-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(401, body.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("detail").GetString()));
    }

    [Fact]
    public async Task Protected_Endpoint_Without_Token_Returns_401()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/devices");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Viewer_Can_Read_But_Cannot_Create_Devices()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var viewerToken = await TestAuth.LoginAsync(anonymous, "viewer", ApiFactory.ViewerPassword);
        using var viewer = TestAuth.Authed(factory, viewerToken);

        var read = await viewer.GetAsync("/api/devices");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var write = await viewer.PostAsJsonAsync("/api/device-groups", new { name = "forbidden-group" });
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }

    [Fact]
    public async Task Operator_Cannot_Access_Admin_Endpoints()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var operatorToken = await TestAuth.LoginAsync(anonymous, "operator", ApiFactory.OperatorPassword);
        using var op = TestAuth.Authed(factory, operatorToken);

        var audit = await op.GetAsync("/api/audit-logs");
        Assert.Equal(HttpStatusCode.Forbidden, audit.StatusCode);

        var users = await op.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, users.StatusCode);
    }

    [Fact]
    public async Task Admin_Can_List_Users_And_Audit_Logs()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, adminToken);

        var users = await admin.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.OK, users.StatusCode);
        var usersBody = await users.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, usersBody.GetArrayLength());

        var audit = await admin.GetAsync("/api/audit-logs?action=auth.login");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var auditBody = await audit.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(auditBody.GetProperty("total").GetInt32() >= 1);
    }

    [Fact]
    public async Task Admin_Can_Create_And_Update_User_And_Disable_Login()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, adminToken);

        var create = await admin.PostAsJsonAsync("/api/users", new
        {
            userName = "tester1",
            displayName = "测试员",
            password = "Passw0rd1",
            role = "Operator"
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        var userId = created.GetProperty("id").GetInt32();

        var duplicate = await admin.PostAsJsonAsync("/api/users", new
        {
            userName = "TESTER1",
            displayName = "重复用户",
            password = "Passw0rd1",
            role = "Viewer"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var weakPassword = await admin.PostAsJsonAsync("/api/users", new
        {
            userName = "tester2",
            displayName = "弱密码",
            password = "short",
            role = "Viewer"
        });
        Assert.Equal(HttpStatusCode.BadRequest, weakPassword.StatusCode);

        // New account can log in.
        _ = await TestAuth.LoginAsync(anonymous, "tester1", "Passw0rd1");

        // Disable the account; login must now fail.
        var update = await admin.PutAsJsonAsync($"/api/users/{userId}", new
        {
            displayName = "测试员",
            role = "Viewer",
            isActive = false
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var disabledLogin = await anonymous.PostAsJsonAsync("/api/auth/login", new { userName = "tester1", password = "Passw0rd1" });
        Assert.Equal(HttpStatusCode.Unauthorized, disabledLogin.StatusCode);
    }

    [Fact]
    public async Task Admin_Cannot_Disable_The_Last_Active_Admin()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, adminToken);

        var usersResponse = await admin.GetAsync("/api/users");
        var users = await usersResponse.Content.ReadFromJsonAsync<JsonElement>();
        var adminId = users.EnumerateArray().First(u => u.GetProperty("userName").GetString() == "admin").GetProperty("id").GetInt32();

        var response = await admin.PutAsJsonAsync($"/api/users/{adminId}", new
        {
            displayName = "系统管理员",
            role = "Admin",
            isActive = false
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
