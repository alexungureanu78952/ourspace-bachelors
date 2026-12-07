using Microsoft.Extensions.Options;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

/// <summary>
/// Periodically applies artifact retention. Runs a few bounded batches per interval so a large backlog is reduced
/// gradually instead of holding one long transaction.
/// </summary>
public sealed partial class ArtifactRetentionService(
    IServiceScopeFactory scopes,
    IOptions<ArtifactRetentionSettings> settings,
    TimeProvider clock,
    ILogger<ArtifactRetentionService> logger) : BackgroundService
{
    private const int MaxBatchesPerRun = 10;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Clamp(settings.Value.IntervalMinutes, 5, 1440));
        var policy = settings.Value.ToPolicy();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<IArtifactRetentionStore>();
                var now = clock.GetUtcNow();
                var purged = 0;
                var deleted = 0;
                var audits = 0;
                for (var batch = 0; batch < MaxBatchesPerRun; batch++)
                {
                    var result = await store.CollectAsync(policy, now, stoppingToken);
                    purged += result.PurgedArtifacts;
                    deleted += result.DeletedArtifacts;
                    audits += result.DeletedAudits;
                    if (result.PurgedArtifacts < policy.BatchSize &&
                        result.DeletedArtifacts < policy.BatchSize &&
                        result.DeletedAudits < policy.BatchSize)
                    {
                        break;
                    }
                }

                if (purged + deleted + audits > 0)
                    LogCollected(logger, purged, deleted, audits);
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

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Artifact retention purged {Purged} versions, deleted {Deleted} unpublished builds and {Audits} audit rows.")]
    private static partial void LogCollected(ILogger logger, int purged, int deleted, int audits);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Artifact retention failed: {Error}")]
    private static partial void LogFailure(ILogger logger, string error);
}
