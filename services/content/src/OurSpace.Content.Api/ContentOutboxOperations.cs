using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OurSpace.Content.Application;
using OurSpace.Content.Infrastructure;

namespace OurSpace.Content.Api;

public sealed class ContentOutboxSettings
{
    public int PollIntervalMilliseconds { get; set; } = 1000;
    public int BatchSize { get; set; } = 50;
    public int ProcessedRetentionDays { get; set; } = 30;
    public int PruneIntervalMinutes { get; set; } = 60;
}

public sealed record ContentOutboxBacklog(int Pending, DateTimeOffset? OldestPendingAt);

public sealed partial class ContentOutboxDispatcher(
    IServiceScopeFactory scopes,
    IContentEventPublisher publisher,
    TimeProvider clock,
    IOptions<ContentOutboxSettings> settings,
    ILogger<ContentOutboxDispatcher> logger)
{
    public async Task<int> DispatchPendingAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ContentDbContext>();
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

    public async Task<int> ReplayAllAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ContentDbContext>();
        var rows = await database.OutboxMessages.AsNoTracking()
            .OrderBy(message => message.OccurredAt)
            .ThenBy(message => message.EventId)
            .ToListAsync(cancellationToken);
        foreach (var row in rows) await publisher.PublishAsync(ToEvent(row), cancellationToken);
        return rows.Count;
    }

    internal static ContentOutboxEvent ToEvent(ContentOutboxMessage row) =>
        new(row.EventId, row.EventType, row.AggregateId, row.AggregateVersion, row.OccurredAt,
            row.CorrelationId, row.CausationId, row.Payload);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Content outbox event {EventId} could not be published; it remains pending.")]
    private static partial void LogPublishFailed(ILogger logger, Guid eventId, Exception exception);
}

public sealed partial class ContentOutboxDispatcherService(
    IServiceScopeFactory scopes,
    IOptions<ContentOutboxSettings> settings,
    ILogger<ContentOutboxDispatcherService> logger) : BackgroundService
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
                    await scope.ServiceProvider.GetRequiredService<ContentOutboxDispatcher>().DispatchPendingAsync(stoppingToken);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Content outbox dispatch cycle failed; it will retry.")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}

public sealed partial class ContentOutboxPruner(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IOptions<ContentOutboxSettings> settings,
    ILogger<ContentOutboxPruner> logger)
{
    private const int MaxBatchesPerRun = 10;

    public async Task<int> PruneAsync(CancellationToken cancellationToken)
    {
        var retentionDays = settings.Value.ProcessedRetentionDays;
        if (retentionDays <= 0) return 0;
        var cutoff = clock.GetUtcNow().AddDays(-retentionDays);
        var deleted = 0;
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ContentDbContext>();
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

    public async Task<ContentOutboxBacklog> GetBacklogAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ContentDbContext>();
        var pending = database.OutboxMessages.AsNoTracking().Where(message => message.ProcessedAt == null);
        var count = await pending.CountAsync(cancellationToken);
        var oldest = await pending.MinAsync(message => (DateTimeOffset?)message.OccurredAt, cancellationToken);
        return new ContentOutboxBacklog(count, oldest);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Pruned {Deleted} dispatched content outbox row(s) older than {RetentionDays} day(s).")]
    private static partial void LogPruned(ILogger logger, int deleted, int retentionDays);
}

public sealed partial class ContentOutboxPrunerService(
    IServiceScopeFactory scopes,
    IOptions<ContentOutboxSettings> settings,
    ILogger<ContentOutboxPrunerService> logger) : BackgroundService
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
                    var pruner = scope.ServiceProvider.GetRequiredService<ContentOutboxPruner>();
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Content outbox has {Pending} pending event(s); oldest occurred at {OldestPendingAt}.")]
    private static partial void LogBacklog(ILogger logger, int pending, DateTimeOffset? oldestPendingAt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Content outbox maintenance cycle failed; it will retry.")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}
