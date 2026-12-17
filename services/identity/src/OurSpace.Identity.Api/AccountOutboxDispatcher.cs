using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OurSpace.Hosting;
using OurSpace.Identity.Infrastructure;

namespace OurSpace.Identity.Api;

public sealed class OutboxDispatchSettings
{
    public int PollIntervalMilliseconds { get; set; } = 1000;
    public int BatchSize { get; set; } = 50;
}

/// <summary>
/// Publishes Identity's durable outbox at least once. Rows stay pending until the broker confirms publication;
/// failures leave the row pending with observable error state for the next cycle.
/// </summary>
public sealed partial class AccountOutboxDispatcher(
    IServiceScopeFactory scopes,
    IAccountLifecyclePublisher publisher,
    TimeProvider clock,
    IOptions<OutboxDispatchSettings> settings,
    ILogger<AccountOutboxDispatcher> logger)
{
    public async Task<int> DispatchPendingAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<IdentityStoreContext>();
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
                row.LastError = Truncate(exception.Message, 2000);
                await database.SaveChangesAsync(cancellationToken);
                LogPublishFailed(logger, row.EventId, exception);
                break;
            }
        }

        return processed;
    }

    /// <summary>
    /// Replays all retained outbox events without changing their processed state. Consumers deduplicate by event ID
    /// and stale-version rules, so this safely rebuilds projections emptied during recovery.
    /// </summary>
    public async Task<int> ReplayAllAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<IdentityStoreContext>();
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

    internal static AccountLifecycleEvent ToEvent(IdentityOutboxMessage row)
    {
        using var payload = JsonDocument.Parse(row.Payload);
        var status = payload.RootElement.GetProperty("status").GetString()
            ?? throw new InvalidOperationException("An outbox event is missing its status snapshot.");
        return new AccountLifecycleEvent(
            row.EventId, row.EventType, row.SchemaVersion, row.Producer, row.AccountId,
            row.AccountVersion, row.OccurredAt, row.CorrelationId, row.CausationId, status);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account lifecycle outbox event {EventId} could not be published; it remains pending.")]
    private static partial void LogPublishFailed(ILogger logger, Guid eventId, Exception exception);
}

public sealed partial class AccountOutboxDispatcherService(
    IServiceScopeFactory scopes,
    IOptions<OutboxDispatchSettings> settings,
    ILogger<AccountOutboxDispatcherService> logger) : BackgroundService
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
                    var dispatcher = scope.ServiceProvider.GetRequiredService<AccountOutboxDispatcher>();
                    await dispatcher.DispatchPendingAsync(stoppingToken);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account lifecycle outbox dispatch cycle failed; it will retry.")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}
