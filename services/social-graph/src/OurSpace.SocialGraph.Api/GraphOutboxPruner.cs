using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OurSpace.SocialGraph.Infrastructure;

namespace OurSpace.SocialGraph.Api;

public sealed record GraphOutboxBacklog(int Pending, DateTimeOffset? OldestPendingAt);

/// <summary>
/// Bounded retention cleanup for dispatched outbox rows plus a lightweight backlog snapshot for observability.
/// Pending rows and rows still in their retention window are never touched.
/// </summary>
public sealed partial class GraphOutboxPruner(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IOptions<GraphOutboxDispatchSettings> settings,
    ILogger<GraphOutboxPruner> logger)
{
    private const int MaxBatchesPerRun = 10;

    public async Task<int> PruneAsync(CancellationToken cancellationToken)
    {
        var retentionDays = settings.Value.ProcessedRetentionDays;
        if (retentionDays <= 0) return 0;
        var cutoff = clock.GetUtcNow().AddDays(-retentionDays);
        var deleted = 0;
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<SocialGraphDbContext>();
        for (var batch = 0; batch < MaxBatchesPerRun; batch++)
        {
            var ids = await database.OutboxMessages.AsNoTracking()
                .Where(message => message.ProcessedAt != null && message.ProcessedAt < cutoff)
                .OrderBy(message => message.ProcessedAt)
                .ThenBy(message => message.EventId)
                .Select(message => message.EventId)
                .Take(settings.Value.BatchSize)
                .ToListAsync(cancellationToken);
            if (ids.Count == 0) break;
            deleted += await database.OutboxMessages
                .Where(message => ids.Contains(message.EventId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        if (deleted > 0) LogPruned(logger, deleted, retentionDays);
        return deleted;
    }

    public async Task<GraphOutboxBacklog> GetBacklogAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<SocialGraphDbContext>();
        var pending = database.OutboxMessages.AsNoTracking().Where(message => message.ProcessedAt == null);
        var count = await pending.CountAsync(cancellationToken);
        var oldest = await pending.MinAsync(message => (DateTimeOffset?)message.OccurredAt, cancellationToken);
        return new GraphOutboxBacklog(count, oldest);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Pruned {Deleted} dispatched social-graph outbox row(s) older than {RetentionDays} day(s).")]
    private static partial void LogPruned(ILogger logger, int deleted, int retentionDays);
}

public sealed partial class GraphOutboxPrunerService(
    IServiceScopeFactory scopes,
    IOptions<GraphOutboxDispatchSettings> settings,
    ILogger<GraphOutboxPrunerService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(settings.Value.PruneIntervalMinutes));
        try
        {
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var pruner = scope.ServiceProvider.GetRequiredService<GraphOutboxPruner>();
                    await pruner.PruneAsync(stoppingToken);
                    var backlog = await pruner.GetBacklogAsync(stoppingToken);
                    if (backlog.Pending > 0) LogBacklog(logger, backlog.Pending, backlog.OldestPendingAt);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    LogCycleFailed(logger, exception);
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Social-graph outbox has {Pending} pending event(s); oldest occurred at {OldestPendingAt}.")]
    private static partial void LogBacklog(ILogger logger, int pending, DateTimeOffset? oldestPendingAt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Social-graph outbox maintenance cycle failed; it will retry.")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}
