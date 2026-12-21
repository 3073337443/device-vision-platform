using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DeviceVision.Collector;
using DeviceVision.Collector.Services;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DeviceVision.Tests;

public sealed class CollectorTests
{
    [Fact]
    public void SimulatedSignalGenerator_Is_Deterministic_And_Spikes_Above_Critical()
    {
        var generator = new SimulatedSignalGenerator();
        var device = new CollectorDevice
        {
            Id = 1,
            Code = "DEV-1",
            Name = "模拟设备",
            Unit = "MPa",
            WarningThreshold = 100,
            CriticalThreshold = 120
        };
        var at = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);

        var first = generator.NextValue(device, at, 5);
        var second = generator.NextValue(device, at, 5);
        Assert.Equal(first, second);

        var values = Enumerable.Range(1, 200)
            .Select(tick => generator.NextValue(device, at.AddSeconds(tick), tick))
            .ToList();

        Assert.Contains(values, value => value > 120);
        Assert.Contains(values, value => value < 100);
    }

    [Fact]
    public async Task FileOfflineQueue_Persists_And_Drains()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"dv-collector-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var queuePath = Path.Combine(directory, "offline-queue.json");

        try
        {
            var options = new CollectorOptions { QueueFilePath = queuePath, MaxQueueSize = 100 };
            var environment = new TestHostEnvironment { ContentRootPath = directory };
            var queue = new FileOfflineQueue(Options.Create(options), environment);

            await queue.EnqueueAsync(new[]
            {
                new TelemetrySample { DeviceId = 1, Value = 1, SampleId = "a", CollectedAtUtc = DateTime.UtcNow },
                new TelemetrySample { DeviceId = 1, Value = 2, SampleId = "b", CollectedAtUtc = DateTime.UtcNow },
                new TelemetrySample { DeviceId = 1, Value = 3, SampleId = "c", CollectedAtUtc = DateTime.UtcNow }
            });
            Assert.Equal(3, queue.Count);

            var reopened = new FileOfflineQueue(Options.Create(options), environment);
            Assert.Equal(3, reopened.Count);

            var peek = await reopened.PeekAsync(2);
            Assert.Equal(2, peek.Count);
            Assert.Equal("a", peek[0].SampleId);

            await reopened.RemoveFirstAsync(2);
            Assert.Equal(1, reopened.Count);

            var remaining = await reopened.PeekAsync(10);
            Assert.Single(remaining);
            Assert.Equal("c", remaining[0].SampleId);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task CollectorEngine_Collects_Executes_Command_And_Reports()
    {
        var queuePath = Path.Combine(Path.GetTempPath(), $"dv-engine-{Guid.NewGuid():N}.json");
        var options = CreateOptions(queuePath);

        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        var operatorToken = await TestAuth.LoginAsync(anonymous, "operator", ApiFactory.OperatorPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        using var op = TestAuth.Authed(factory, operatorToken);

        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "ENGINE-DEV-1", warning: 10, critical: 20);

        try
        {
            using var http = factory.CreateClient();
            var api = new CollectorApiClient(http, Options.Create(options));
            var queue = new FileOfflineQueue(Options.Create(options), new TestHostEnvironment());
            var engine = new CollectorEngine(
                api,
                new SimulatedSignalGenerator(),
                queue,
                Options.Create(options),
                NullLogger<CollectorEngine>.Instance);

            await engine.RunCycleAsync();

            Assert.Equal(1, engine.DeviceCount);
            Assert.Equal(0, engine.PendingSampleCount);

            var telemetry = await admin.GetFromJsonAsync<JsonElement>($"/api/telemetry?deviceId={deviceId}");
            Assert.Equal(1, telemetry.GetProperty("total").GetInt32());

            var commandResponse = await op.PostAsJsonAsync($"/api/devices/{deviceId}/commands", new
            {
                type = "set_interval",
                payload = new { intervalSeconds = 9 }
            });
            commandResponse.EnsureSuccessStatusCode();
            var command = await commandResponse.Content.ReadFromJsonAsync<JsonElement>();
            var commandId = command.GetProperty("id").GetInt64();

            await engine.RunCycleAsync();

            var commandAfter = await admin.GetFromJsonAsync<JsonElement>($"/api/commands/{commandId}");
            Assert.Equal("Completed", commandAfter.GetProperty("status").GetString());
            Assert.Contains("9", commandAfter.GetProperty("resultMessage").GetString());
        }
        finally
        {
            if (File.Exists(queuePath)) File.Delete(queuePath);
        }
    }

    [Fact]
    public async Task CollectorEngine_Queues_On_Failure_And_Flushes_On_Next_Cycle()
    {
        var queuePath = Path.Combine(Path.GetTempPath(), $"dv-engine-flaky-{Guid.NewGuid():N}.json");
        var options = CreateOptions(queuePath);

        using var factory = new ApiFactory();
        using var anonymous = factory.CreateClient();
        var adminToken = await TestAuth.LoginAsync(anonymous, "admin", ApiFactory.AdminPassword);
        using var admin = TestAuth.Authed(factory, adminToken);
        var (_, deviceId) = await TestData.CreateDeviceAsync(admin, code: "ENGINE-FLAKY-1", warning: 10, critical: 20);

        try
        {
            var handler = new FlakyHandler { FailTelemetryCount = 1 };
            using var http = factory.CreateDefaultClient(handler);
            var api = new CollectorApiClient(http, Options.Create(options));
            var queue = new FileOfflineQueue(Options.Create(options), new TestHostEnvironment());
            var engine = new CollectorEngine(
                api,
                new SimulatedSignalGenerator(),
                queue,
                Options.Create(options),
                NullLogger<CollectorEngine>.Instance);

            await engine.RunCycleAsync();
            Assert.Equal(1, engine.QueuedSampleCount);
            Assert.Equal(0, engine.PendingSampleCount);

            await engine.RunCycleAsync();
            Assert.Equal(0, engine.QueuedSampleCount);

            var telemetry = await admin.GetFromJsonAsync<JsonElement>($"/api/telemetry?deviceId={deviceId}");
            Assert.Equal(1, telemetry.GetProperty("total").GetInt32());
        }
        finally
        {
            if (File.Exists(queuePath)) File.Delete(queuePath);
        }
    }

    private static CollectorOptions CreateOptions(string queuePath) => new()
    {
        ApiBaseUrl = "http://localhost",
        ApiKey = ApiFactory.CollectorApiKey,
        TickSeconds = 1,
        DefaultIntervalSeconds = 5,
        BatchSize = 100,
        QueueFilePath = queuePath,
        MaxQueueSize = 100,
        RequestTimeoutSeconds = 5
    };

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "DeviceVision.Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class FlakyHandler : DelegatingHandler
    {
        public int FailTelemetryCount { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (FailTelemetryCount > 0 &&
                request.RequestUri is not null &&
                request.RequestUri.AbsolutePath.EndsWith("/api/telemetry/batch", StringComparison.OrdinalIgnoreCase))
            {
                FailTelemetryCount--;
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent("service unavailable")
                };
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }
}
