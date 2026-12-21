using Microsoft.Extensions.Options;

namespace DeviceVision.Collector.Services;

public sealed class CollectorWorker : BackgroundService
{
    private readonly CollectorEngine _engine;
    private readonly CollectorOptions _options;
    private readonly ILogger<CollectorWorker> _logger;

    public CollectorWorker(CollectorEngine engine, IOptions<CollectorOptions> options, ILogger<CollectorWorker> logger)
    {
        _engine = engine;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Collector worker started. Api={ApiBaseUrl}, tick={TickSeconds}s, defaultInterval={IntervalSeconds}s",
            _options.ApiBaseUrl, _options.TickSeconds, _options.DefaultIntervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _engine.RunCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Collector cycle failed; retrying in {TickSeconds}s.", _options.TickSeconds);
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _options.TickSeconds)), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Collector worker stopped.");
    }
}
