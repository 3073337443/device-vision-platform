using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using DeviceVision.Vision.Core.Api;
using DeviceVision.Vision.Core.Plc;
using Xunit;

namespace DeviceVision.Tests;

public sealed class ModbusAndApiClientTests
{
    [Fact]
    public async Task ModbusTcpPlcClient_Writes_Two_Registers_And_Validates_Echo()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var received = new List<(ushort Address, ushort Value)>();

        var server = Task.Run(async () =>
        {
            using var tcp = await listener.AcceptTcpClientAsync();
            await using var stream = tcp.GetStream();
            for (var i = 0; i < 2; i++)
            {
                var buffer = new byte[12];
                await stream.ReadExactlyAsync(buffer);
                received.Add((
                    BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(8, 2)),
                    BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(10, 2))));
                await stream.WriteAsync(buffer);
            }
        });

        try
        {
            var client = new ModbusTcpPlcClient(new ModbusPlcOptions
            {
                Host = "127.0.0.1",
                Port = port,
                TimeoutMilliseconds = 3000,
                ResultRegister = 0,
                ValueRegister = 1,
                ValueScale = 100
            });

            var result = await client.WriteResultAsync(true, 30.05);
            Assert.True(result.Success, result.Message);
            Assert.False(result.Simulated);

            await server;
            Assert.Equal(2, received.Count);
            Assert.Equal((0, (ushort)1), received[0]);
            Assert.Equal((1, (ushort)3005), received[1]);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task ModbusTcpPlcClient_Returns_Failure_When_Server_Unreachable()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var client = new ModbusTcpPlcClient(new ModbusPlcOptions
        {
            Host = "127.0.0.1",
            Port = port,
            TimeoutMilliseconds = 300
        });

        var result = await client.WriteResultAsync(false, 29.9);
        Assert.False(result.Success);
        Assert.Contains("失败", result.Message);
    }

    [Fact]
    public async Task SimulatedPlcClient_Records_History()
    {
        var plc = new SimulatedPlcClient();

        var first = await plc.WriteResultAsync(true, 30.01);
        var second = await plc.WriteResultAsync(false, 30.45);

        Assert.True(first.Success);
        Assert.True(first.Simulated);
        Assert.Contains("OK", first.Message);
        Assert.Contains("NG", second.Message);
        Assert.Equal(2, plc.History.Count);
    }

    [Fact]
    public async Task InspectionApiClient_Logs_In_Uploads_And_Reports_Validation_Errors()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var api = new InspectionApiClient(http);

        var login = await api.LoginAsync("operator", ApiFactory.OperatorPassword);
        Assert.False(string.IsNullOrWhiteSpace(login.Token));
        Assert.Equal("产线操作员", login.DisplayName);

        var upload = await api.UploadInspectionAsync(login.Token, new InspectionUploadRequest
        {
            Station = "视觉工位-A",
            ProductCode = "PRD-1001",
            BatchNo = "B001",
            Result = "OK",
            MeasuredWidthMm = 30.01,
            StandardWidthMm = 30.0,
            ToleranceMm = 0.1,
            DurationMs = 25,
            Source = "Vision",
            InspectedAtUtc = DateTime.UtcNow
        });
        Assert.True(upload.Success, upload.Message);
        Assert.True(upload.Id is > 0);

        var invalid = await api.UploadInspectionAsync(login.Token, new InspectionUploadRequest
        {
            Station = string.Empty,
            Result = "OK",
            DurationMs = 10
        });
        Assert.False(invalid.Success);
        Assert.Equal(400, invalid.StatusCode);
        Assert.False(invalid.Retryable);

        var wrongPassword = await Assert.ThrowsAsync<VisionApiException>(() => api.LoginAsync("operator", "wrong-password"));
        Assert.Equal(401, wrongPassword.StatusCode);

        using var adminHttp = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(adminHttp, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        var list = await admin.GetFromJsonAsync<JsonElement>("/api/inspections?station=视觉工位-A");
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        Assert.Equal("PRD-1001", list.GetProperty("items")[0].GetProperty("productCode").GetString());
    }

    [Fact]
    public async Task PendingUploadQueue_Persists_And_Removes_Items()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dv-pending-{Guid.NewGuid():N}.json");
        try
        {
            var queue = new PendingUploadQueue(path);
            await queue.EnqueueAsync(new InspectionUploadRequest { Station = "S1", Result = "OK" });
            await queue.EnqueueAsync(new InspectionUploadRequest { Station = "S2", Result = "NG", DefectType = "划痕" });

            var reopened = new PendingUploadQueue(path);
            Assert.Equal(2, reopened.Count);

            var peek = await reopened.PeekAsync(1);
            Assert.Single(peek);
            Assert.Equal("S1", peek[0].Station);

            await reopened.RemoveFirstAsync(1);
            Assert.Equal(1, reopened.Count);
            var remaining = await reopened.PeekAsync(10);
            Assert.Equal("S2", remaining[0].Station);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
