using Microsoft.Extensions.Options;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

/// <summary>
/// Periodically removes old avatar assets that are no longer referenced by current content or the current
/// publication. The database query performs the reference check atomically with the deletion.
/// </summary>
public sealed partial class AvatarGarbageCollector(
    IServiceScopeFactory scopes,
    IOptions<AvatarMaintenanceSettings> settings,
    TimeProvider clock,
    ILogger<AvatarGarbageCollector> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Clamp(settings.Value.IntervalMinutes, 1, 1440));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<IAvatarStore>();
                var deleted = await store.CollectGarbageAsync(
                    clock.GetUtcNow().AddHours(-settings.Value.RetentionHours), stoppingToken);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Avatar garbage collection removed {Count} assets.")]
    private static partial void LogCollected(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Avatar garbage collection failed: {Error}")]
    private static partial void LogFailure(ILogger logger, string error);
}
