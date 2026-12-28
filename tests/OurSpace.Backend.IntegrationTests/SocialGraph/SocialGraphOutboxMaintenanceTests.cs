extern alias GraphApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OurSpace.SocialGraph.Application;
using OurSpace.SocialGraph.Infrastructure;
using Xunit;
using GraphOutboxDispatchSettings = GraphApi::OurSpace.SocialGraph.Api.GraphOutboxDispatchSettings;

namespace OurSpace.Backend.IntegrationTests;

public sealed class SocialGraphOutboxMaintenanceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task ReplayPublishesRetainedRowsWithoutChangingProcessedState()
    {
        var connection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var database = Context(connection)) await database.Database.MigrateAsync();
        var pendingId = Guid.NewGuid();
        var processedId = Guid.NewGuid();
        var pendingOccurred = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var processedOccurred = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var processedAt = new DateTimeOffset(2026, 12, 1, 9, 5, 0, TimeSpan.Zero);
        await using (var database = Context(connection))
        {
            database.OutboxMessages.AddRange(NewRow(pendingId, "social-graph.friend-request-created.v1", pendingOccurred, processedAt: null),
                NewRow(processedId, "social-graph.friend-request-declined.v1", processedOccurred, processedAt));
            await database.SaveChangesAsync();
        }

        await using var provider = Provider(connection);
        var publisher = new RecordingPublisher();
        var dispatcher = Dispatcher(provider, publisher);
        Assert.Equal(2, await dispatcher.ReplayAllAsync(CancellationToken.None));
        Assert.Equal([processedId, pendingId], publisher.Events.Select(item => item.EventId).ToArray());

        await using var verification = Context(connection);
        var pending = await verification.OutboxMessages.AsNoTracking().SingleAsync(item => item.EventId == pendingId);
        var processed = await verification.OutboxMessages.AsNoTracking().SingleAsync(item => item.EventId == processedId);
        Assert.Null(pending.ProcessedAt);
        Assert.Equal(0, pending.AttemptCount);
        Assert.Equal(processedAt, processed.ProcessedAt);
        Assert.Equal(0, processed.AttemptCount);
    }

    [Fact]
    public async Task PruneDeletesOnlyExpiredProcessedRowsAndReportsPendingBacklog()
    {
        var connection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var database = Context(connection)) await database.Database.MigrateAsync();
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualClock(now);
        var expiredId = Guid.NewGuid();
        var recentId = Guid.NewGuid();
        var pendingId = Guid.NewGuid();
        await using (var database = Context(connection))
        {
            database.OutboxMessages.AddRange(
                NewRow(expiredId, "social-graph.friend-request-created.v1", now.AddDays(-40), now.AddDays(-31)),
                NewRow(recentId, "social-graph.friend-request-created.v1", now.AddDays(-20), now.AddDays(-10)),
                NewRow(pendingId, "social-graph.friend-request-created.v1", now.AddDays(-100), processedAt: null));
            await database.SaveChangesAsync();
        }

        await using var provider = Provider(connection);
        var settings = new GraphOutboxDispatchSettings { BatchSize = 5, ProcessedRetentionDays = 30 };
        var pruner = Pruner(provider, clock, settings);
        var before = await pruner.GetBacklogAsync(CancellationToken.None);
        Assert.Equal(1, before.Pending);
        Assert.Equal(now.AddDays(-100), before.OldestPendingAt);

        Assert.Equal(1, await pruner.PruneAsync(CancellationToken.None));
        await using (var verification = Context(connection))
        {
            var ids = await verification.OutboxMessages.AsNoTracking().Select(item => item.EventId).ToListAsync();
            Assert.Equal([recentId, pendingId], ids.OrderBy(id => id == pendingId).ToArray());
        }

        var disabled = Pruner(provider, clock, new GraphOutboxDispatchSettings { BatchSize = 5, ProcessedRetentionDays = 0 });
        Assert.Equal(0, await disabled.PruneAsync(CancellationToken.None));
        var after = await pruner.GetBacklogAsync(CancellationToken.None);
        Assert.Equal(1, after.Pending);
    }

    private sealed class RecordingPublisher : ISocialGraphEventPublisher
    {
        public List<GraphOutboxEvent> Events { get; } = [];

        public Task PublishAsync(GraphOutboxEvent graphEvent, CancellationToken cancellationToken)
        {
            Events.Add(graphEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static ServiceProvider Provider(string connection)
    {
        var services = new ServiceCollection();
        services.AddDbContext<SocialGraphDbContext>(options => options.UseNpgsql(connection));
        return services.BuildServiceProvider();
    }

    private static GraphOutboxMessage NewRow(
        Guid eventId, string eventType, DateTimeOffset occurredAt, DateTimeOffset? processedAt) => new()
        {
            EventId = eventId,
            EventType = eventType,
            SchemaVersion = 1,
            Producer = SocialGraphEventTypes.Producer,
            AggregateId = Guid.NewGuid(),
            AggregateVersion = 1,
            OccurredAt = occurredAt,
            CorrelationId = "contract-test",
            Payload = "{}",
            ProcessedAt = processedAt,
        };

    private static GraphApi::OurSpace.SocialGraph.Api.GraphOutboxDispatcher Dispatcher(
        ServiceProvider provider, ISocialGraphEventPublisher publisher) =>
        new(provider.GetRequiredService<IServiceScopeFactory>(), publisher, TimeProvider.System,
            Options.Create(new GraphOutboxDispatchSettings { BatchSize = 10 }),
            NullLogger<GraphApi::OurSpace.SocialGraph.Api.GraphOutboxDispatcher>.Instance);

    private static GraphApi::OurSpace.SocialGraph.Api.GraphOutboxPruner Pruner(
        ServiceProvider provider, TimeProvider clock, GraphOutboxDispatchSettings settings) =>
        new(provider.GetRequiredService<IServiceScopeFactory>(), clock, Options.Create(settings),
            NullLogger<GraphApi::OurSpace.SocialGraph.Api.GraphOutboxPruner>.Instance);

    private static SocialGraphDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<SocialGraphDbContext>().UseNpgsql(Pg.Test(connection)).Options);
}
