using Microsoft.Extensions.Options;
using OurSpace.Content.Application;

namespace OurSpace.Content.Api;

public sealed partial class MediaGarbageCollector(
    IServiceScopeFactory scopes,
    IOptions<MediaMaintenanceSettings> settings,
    TimeProvider clock,
    ILogger<MediaGarbageCollector> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Clamp(settings.Value.IntervalMinutes, 1, 1440));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<IMediaStore>();
                var cutoff = clock.GetUtcNow().AddHours(-settings.Value.RetentionHours);
                var deleted = await store.CollectGarbageAsync(cutoff, stoppingToken);
                if (deleted > 0) LogCollected(logger, deleted);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailure(logger, exception.Message);
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Media garbage collection removed {Count} assets.")]
    private static partial void LogCollected(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Media garbage collection failed: {Error}")]
    private static partial void LogFailure(ILogger logger, string error);
}
