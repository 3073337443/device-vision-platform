using DeviceVision.Collector;
using DeviceVision.Collector.Services;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<CollectorOptions>(builder.Configuration.GetSection(CollectorOptions.SectionName));
builder.Services.AddHttpClient<CollectorApiClient>();
builder.Services.AddSingleton<SimulatedSignalGenerator>();
builder.Services.AddSingleton<FileOfflineQueue>();
builder.Services.AddSingleton<CollectorEngine>();
builder.Services.AddHostedService<CollectorWorker>();

var options = builder.Configuration.GetSection(CollectorOptions.SectionName).Get<CollectorOptions>() ?? new CollectorOptions();
if (string.IsNullOrWhiteSpace(options.ApiKey) || options.ApiKey.Length < 16)
{
    throw new InvalidOperationException("Collector:ApiKey must be configured with at least 16 characters (env Collector__ApiKey).");
}
if (!Uri.TryCreate(options.ApiBaseUrl, UriKind.Absolute, out _))
{
    throw new InvalidOperationException("Collector:ApiBaseUrl must be an absolute URL (env Collector__ApiBaseUrl).");
}

var host = builder.Build();
await host.RunAsync();
