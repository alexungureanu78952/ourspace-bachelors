using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OurSpace.SocialGraph.Application;
using OurSpace.SocialGraph.Infrastructure;

namespace OurSpace.SocialGraph.Api;

public sealed class GraphOutboxDispatchSettings
{
    public int PollIntervalMilliseconds { get; set; } = 1000;
    public int BatchSize { get; set; } = 50;
    public int ProcessedRetentionDays { get; set; } = 30;
    public int PruneIntervalMinutes { get; set; } = 60;
}

public sealed partial class GraphOutboxDispatcher(
    IServiceScopeFactory scopes,
    ISocialGraphEventPublisher publisher,
    TimeProvider clock,
    IOptions<GraphOutboxDispatchSettings> settings,
    ILogger<GraphOutboxDispatcher> logger)
{
    public async Task<int> DispatchPendingAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<SocialGraphDbContext>();
        var batch = await database.OutboxMessages
            .Where(message => message.ProcessedAt == null)
            .OrderBy(message => message.OccurredAt)
            .ThenBy(message => message.EventId)
            .Take(settings.Value.BatchSize)
            .ToListAsync(cancellationToken);
        var processed = 0;
        foreach (var row in batch)
        {
            row.AttemptCount++;
            row.LastAttemptAt = clock.GetUtcNow();
            try
            {
                await publisher.PublishAsync(ToEvent(row), cancellationToken);
                row.ProcessedAt = clock.GetUtcNow();
                row.LastError = null;
                await database.SaveChangesAsync(cancellationToken);
                processed++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                row.LastError = exception.Message.Length <= 2000 ? exception.Message : exception.Message[..2000];
                await database.SaveChangesAsync(cancellationToken);
                LogPublishFailed(logger, row.EventId, exception);
                break;
            }
        }

        return processed;
    }

    /// <summary>
    /// Replays every retained outbox event without changing its processed state. Consumers must deduplicate by
    /// event ID and ignore stale aggregate versions, so replay is safe for rebuilding projections.
    /// </summary>
    public async Task<int> ReplayAllAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<SocialGraphDbContext>();
        var rows = await database.OutboxMessages.AsNoTracking()
            .OrderBy(message => message.OccurredAt)
            .ThenBy(message => message.EventId)
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            await publisher.PublishAsync(ToEvent(row), cancellationToken);
        }

        return rows.Count;
    }

    internal static GraphOutboxEvent ToEvent(GraphOutboxMessage row) =>
        new(row.EventId, row.EventType, row.AggregateId, row.AggregateVersion, row.OccurredAt,
            row.CorrelationId, row.CausationId, row.Payload);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Social-graph outbox event {EventId} could not be published; it remains pending.")]
    private static partial void LogPublishFailed(ILogger logger, Guid eventId, Exception exception);
}

public sealed partial class GraphOutboxDispatcherService(
    IServiceScopeFactory scopes,
    IOptions<GraphOutboxDispatchSettings> settings,
    ILogger<GraphOutboxDispatcherService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(settings.Value.PollIntervalMilliseconds));
        try
        {
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<GraphOutboxDispatcher>().DispatchPendingAsync(stoppingToken);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Social-graph outbox dispatch cycle failed; it will retry.")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}
