extern alias IdentityApi;
using System.Collections.Concurrent;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OurSpace.Hosting;
using OurSpace.Identity.Infrastructure;
using OurSpace.Profiles.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

[Collection("RabbitMq")]
public sealed class AccountLifecycleBrokerTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task OutboxDispatcherPublishesThroughRealRabbitMqAndProfilesDeduplicatesAndRebuilds()
    {
        await using var broker = await RabbitMqTestBroker.CreateAsync();
        var identityConnection = await CreateMigratedDatabaseAsync(identity: true);
        var profilesConnection = await CreateMigratedDatabaseAsync(identity: false);
        var accountId = Guid.NewGuid();
        var services = new ServiceCollection();
        services.AddDbContext<IdentityStoreContext>(options => options.UseNpgsql(identityConnection));
        await using var provider = services.BuildServiceProvider();
        using (var scope = provider.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<IdentityStoreContext>();
            database.Users.Add(Account(accountId));
            await database.SaveChangesAsync();
            await new AccountLifecycleService(database, TimeProvider.System).TransitionAsync(
                accountId, 1, AccountStatus.Suspended, "broker-test", null, CancellationToken.None);
        }

        using var consumerCts = new CancellationTokenSource();
        var deliveries = 0;
        var consumerTask = broker.CreateConsumer().ConsumeAsync(broker.Settings.ProfilesQueue, async (lifecycleEvent, cancellationToken) =>
        {
            await using var database = ProfilesContext(profilesConnection);
            var result = await new ProfilesAccountLifecycleHandler(database, TimeProvider.System)
                .HandleAsync(lifecycleEvent, cancellationToken);
            Interlocked.Increment(ref deliveries);
            return result;
        }, consumerCts.Token);

        await using var publisher = broker.CreatePublisher();
        var dispatcher = new IdentityApi::OurSpace.Identity.Api.AccountOutboxDispatcher(
            provider.GetRequiredService<IServiceScopeFactory>(), publisher, TimeProvider.System,
            Options.Create(new IdentityApi::OurSpace.Identity.Api.OutboxDispatchSettings { BatchSize = 10 }),
            NullLogger<IdentityApi::OurSpace.Identity.Api.AccountOutboxDispatcher>.Instance);
        Assert.Equal(1, await dispatcher.DispatchPendingAsync(CancellationToken.None));
        await RabbitMqTestBroker.WaitUntilAsync(async () =>
        {
            await using var database = ProfilesContext(profilesConnection);
            return await database.AccountStatusProjections.AnyAsync(item =>
                item.AccountId == accountId && item.Version == 2 && item.Status == "Suspended");
        }, "initial Profiles projection");
        Assert.Equal(1, Volatile.Read(ref deliveries));
        await using (var database = ProfilesContext(profilesConnection))
            Assert.Equal(1, await database.AccountLifecycleInboxMessages.CountAsync(item => item.AccountId == accountId));
        using (var scope = provider.CreateScope())
        {
            var row = await scope.ServiceProvider.GetRequiredService<IdentityStoreContext>()
                .OutboxMessages.AsNoTracking().SingleAsync(item => item.AccountId == accountId);
            Assert.NotNull(row.ProcessedAt);
            Assert.Equal(1, row.AttemptCount);
        }

        Assert.Equal(1, await dispatcher.ReplayAllAsync(CancellationToken.None));
        await RabbitMqTestBroker.WaitUntilAsync(
            () => Task.FromResult(Volatile.Read(ref deliveries) >= 2), "duplicate event delivery");
        await using (var database = ProfilesContext(profilesConnection))
        {
            Assert.Equal(1, await database.AccountLifecycleInboxMessages.CountAsync(item => item.AccountId == accountId));
            var projection = await database.AccountStatusProjections.AsNoTracking().SingleAsync(item => item.AccountId == accountId);
            Assert.Equal("Suspended", projection.Status);
            Assert.Equal(2, projection.Version);
        }

        await using (var database = ProfilesContext(profilesConnection))
        {
            await database.AccountLifecycleInboxMessages.Where(item => item.AccountId == accountId).ExecuteDeleteAsync();
            await database.AccountStatusProjections.Where(item => item.AccountId == accountId).ExecuteDeleteAsync();
        }

        Assert.Equal(1, await dispatcher.ReplayAllAsync(CancellationToken.None));
        await RabbitMqTestBroker.WaitUntilAsync(async () =>
        {
            await using var database = ProfilesContext(profilesConnection);
            return await database.AccountStatusProjections.AnyAsync(item =>
                item.AccountId == accountId && item.Version == 2 && item.Status == "Suspended");
        }, "rebuilt Profiles projection");
        await using (var database = ProfilesContext(profilesConnection))
            Assert.Equal(1, await database.AccountLifecycleInboxMessages.CountAsync(item => item.AccountId == accountId));

        consumerCts.Cancel();
        await consumerTask;
    }

    [Fact]
    public async Task BrokerConsumerRetriesDeadLettersAndRoutesPoisonMessages()
    {
        await using var broker = await RabbitMqTestBroker.CreateAsync(settings =>
        {
            settings.MaxRetries = 2;
            settings.RetryDelayMilliseconds = 50;
        });
        var recoverAccount = Guid.NewGuid();
        var failingAccount = Guid.NewGuid();
        var recoverEvent = Event(recoverAccount, 2, "Suspended");
        var failingEvent = Event(failingAccount, 2, "Suspended");
        var calls = new ConcurrentDictionary<Guid, int>();
        using var cts = new CancellationTokenSource();
        var consumerTask = broker.CreateConsumer().ConsumeAsync(broker.Settings.ProfilesQueue, (lifecycleEvent, _) =>
        {
            var attempt = calls.AddOrUpdate(lifecycleEvent.AccountId, 1, (_, current) => current + 1);
            if (lifecycleEvent.AccountId == recoverAccount)
                return Task.FromResult(attempt < 3 ? AccountLifecycleHandleResult.Retry : AccountLifecycleHandleResult.Ack);
            if (lifecycleEvent.AccountId == failingAccount)
                throw new InvalidOperationException("transient database failure");
            return Task.FromResult(AccountLifecycleHandleResult.Ack);
        }, cts.Token);

        await broker.PublishRawAsync(AccountLifecycleEventCodec.Serialize(recoverEvent));
        await RabbitMqTestBroker.WaitUntilAsync(
            () => Task.FromResult(calls.TryGetValue(recoverAccount, out var count) && count >= 3),
            "recovered event after two retries");
        await Task.Delay(150);
        Assert.Equal(3, calls[recoverAccount]);
        Assert.Empty(await broker.DrainAsync(broker.Settings.ProfilesQueue));

        await broker.PublishRawAsync(AccountLifecycleEventCodec.Serialize(failingEvent));
        var deadQueue = broker.Settings.ProfilesQueue + AccountLifecycleProtocol.DeadLetterSuffix;
        (byte[] Body, RabbitMQ.Client.IReadOnlyBasicProperties Properties)? dead = null;
        await RabbitMqTestBroker.WaitUntilAsync(async () =>
        {
            if (dead is null) dead = await broker.TryGetAsync(deadQueue);
            return dead is not null && calls.TryGetValue(failingAccount, out var count) && count >= 3;
        }, "bounded retries to dead-letter queue");
        Assert.Equal(3, calls[failingAccount]);
        Assert.Equal(AccountLifecycleEventCodec.Serialize(failingEvent), dead!.Value.Body);
        Assert.Equal("2", RetryHeader(dead.Value.Properties, "x-retry-count")?.ToString());
        Assert.Contains("transient database failure", ErrorHeader(dead.Value.Properties));

        var malformed = Encoding.UTF8.GetBytes("{not-json");
        var unsupported = AccountLifecycleEventCodec.Serialize(Event(Guid.NewGuid(), 2, "Suspended") with
        {
            EventType = "identity.unknown-event.v1",
        });
        await broker.PublishRawAsync(malformed);
        await broker.PublishRawAsync(unsupported);
        var deadMessages = new List<(byte[] Body, RabbitMQ.Client.IReadOnlyBasicProperties Properties)> { dead.Value };
        await RabbitMqTestBroker.WaitUntilAsync(async () =>
        {
            while (deadMessages.Count < 3 && await broker.TryGetAsync(deadQueue) is { } message)
                deadMessages.Add(message);
            return deadMessages.Count == 3;
        }, "poison messages on dead-letter queue");
        Assert.Contains(deadMessages, item => item.Body.SequenceEqual(malformed));
        Assert.Contains(deadMessages, item => item.Body.SequenceEqual(unsupported));
        Assert.Equal(6, calls.Values.Sum());
        Assert.Contains(deadMessages.Skip(1), item => ErrorHeader(item.Properties).Contains("Malformed event JSON", StringComparison.Ordinal));
        Assert.Contains(deadMessages.Skip(1), item => ErrorHeader(item.Properties).Contains("Unsupported event type or schema version", StringComparison.Ordinal));

        cts.Cancel();
        await consumerTask;
    }

    [Fact]
    public async Task ConsumerAndPublisherReconnectAfterBrokerRestart()
    {
        await using var broker = await RabbitMqTestBroker.CreateAsync();
        if (string.IsNullOrEmpty(RabbitMqTestBroker.ContainerName))
            throw new InvalidOperationException("OURSPACE_TEST_RABBITMQ_CONTAINER must name the disposable broker container.");
        var received = new ConcurrentQueue<Guid>();
        using var cts = new CancellationTokenSource();
        var consumerTask = broker.CreateConsumer().ConsumeAsync(broker.Settings.ProfilesQueue, (lifecycleEvent, _) =>
        {
            received.Enqueue(lifecycleEvent.EventId);
            return Task.FromResult(AccountLifecycleHandleResult.Ack);
        }, cts.Token);

        await using var publisher = broker.CreatePublisher();
        var before = Event(Guid.NewGuid(), 2, "Suspended");
        await publisher.PublishAsync(before, CancellationToken.None);
        await RabbitMqTestBroker.WaitUntilAsync(
            () => Task.FromResult(received.Contains(before.EventId)), "event before restart");

        var restartError = await RabbitMqTestBroker.RestartContainerAsync();
        Assert.Null(restartError);
        var after = Event(Guid.NewGuid(), 2, "Suspended");
        await RabbitMqTestBroker.WaitUntilAsync(async () =>
        {
            try
            {
                await publisher.PublishAsync(after, CancellationToken.None);
                return true;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return false;
            }
        }, "publish after broker restart", 90);
        await RabbitMqTestBroker.WaitUntilAsync(
            () => Task.FromResult(received.Contains(after.EventId)), "event after broker restart", 90);
        Assert.Contains(before.EventId, received);

        cts.Cancel();
        await consumerTask;
    }

    private static string ErrorHeader(RabbitMQ.Client.IReadOnlyBasicProperties properties)
    {
        if (properties.Headers is null || !properties.Headers.TryGetValue("x-error", out var value) || value is null)
            return string.Empty;
        return value switch
        {
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            string text => text,
            _ => value.ToString() ?? string.Empty,
        };
    }

    private static object? RetryHeader(RabbitMQ.Client.IReadOnlyBasicProperties properties, string name) =>
        properties.Headers is not null && properties.Headers.TryGetValue(name, out var value) ? value : null;

    private static AccountLifecycleEvent Event(Guid accountId, long version, string status) =>
        new(Guid.NewGuid(), AccountLifecycleProtocol.EventType, AccountLifecycleProtocol.SchemaVersion,
            AccountLifecycleProtocol.Producer, accountId, version, DateTimeOffset.UtcNow, "broker-test", null, status);

    private static IdentityUserAccount Account(Guid id)
    {
        var email = "broker-" + id.ToString("N") + "@example.test";
        return new IdentityUserAccount
        {
            Id = id,
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            Status = AccountStatus.Active,
            AccountVersion = 1,
        };
    }

    private async Task<string> CreateMigratedDatabaseAsync(bool identity)
    {
        var connection = await postgres.CreateDatabaseAsync();
        if (identity)
        {
            await using var database = new IdentityStoreContext(new DbContextOptionsBuilder<IdentityStoreContext>()
                .UseNpgsql(connection).Options);
            await database.Database.MigrateAsync();
        }
        else
        {
            await using var database = ProfilesContext(connection);
            await database.Database.MigrateAsync();
        }

        return connection;
    }

    private static ProfilesDbContext ProfilesContext(string connection) =>
        new(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(connection).Options);
}
