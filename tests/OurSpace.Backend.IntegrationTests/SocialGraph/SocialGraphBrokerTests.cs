extern alias GraphApi;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OurSpace.Hosting;
using OurSpace.SocialGraph.Application;
using OurSpace.SocialGraph.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

[Collection("RabbitMq")]
public sealed class SocialGraphBrokerTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task OutboxDispatcherRetriesThenPublishesVersionedEnvelope()
    {
        await using var broker = await RabbitMqTestBroker.CreateAsync();
        var connection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var database = Context(connection)) await database.Database.MigrateAsync();
        var exchange = broker.Settings.Exchange + ".social-graph";
        var queue = exchange + ".queue";
        await using (var adminConnection = await RabbitMqTestBroker.ConnectWithRetryAsync(
            broker.Settings, "ourspace-social-graph-test"))
        await using (var adminChannel = await adminConnection.CreateChannelAsync())
        {
            await RabbitMqTopology.ProvisionSocialGraphAsync(adminChannel, exchange, CancellationToken.None);
            await adminChannel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false,
                arguments: null, passive: false, noWait: false, cancellationToken: CancellationToken.None);
            await adminChannel.QueueBindAsync(queue, exchange, "#", arguments: null, noWait: false,
                cancellationToken: CancellationToken.None);
        }

        try
        {
            var alice = Guid.NewGuid();
            var bob = Guid.NewGuid();
            var accounts = new TestIdentityAccountClient();
            accounts.AddActiveAccount(alice);
            accounts.AddActiveAccount(bob);
            var services = new ServiceCollection();
            services.AddDbContext<SocialGraphDbContext>(options => options.UseNpgsql(connection));
            await using var provider = services.BuildServiceProvider();
            using (var scope = provider.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<SocialGraphDbContext>();
                var operations = new GraphOperations(
                    new EfGraphStore(database), new FixedCurrentUser(alice, 1), accounts, TimeProvider.System);
                await operations.SendFriendRequestAsync(bob, CancellationToken.None);
            }

            await using (var failingPublisher = new RabbitMqSocialGraphEventPublisher(Options.Create(
                SocialGraphSettings(broker.Settings, exchange, port: 1))))
            {
                var failingDispatcher = Dispatcher(provider, failingPublisher);
                Assert.Equal(0, await failingDispatcher.DispatchPendingAsync(CancellationToken.None));
            }

            await using (var database = Context(connection))
            {
                var row = await database.OutboxMessages.AsNoTracking().SingleAsync();
                Assert.Null(row.ProcessedAt);
                Assert.Equal(1, row.AttemptCount);
                Assert.NotNull(row.LastError);
                Assert.Null(await broker.TryGetAsync(queue));
            }

            await using var publisher = new RabbitMqSocialGraphEventPublisher(Options.Create(
                SocialGraphSettings(broker.Settings, exchange)));
            var dispatcher = Dispatcher(provider, publisher);
            Assert.Equal(1, await dispatcher.DispatchPendingAsync(CancellationToken.None));
            Assert.Equal(0, await dispatcher.DispatchPendingAsync(CancellationToken.None));

            GraphOutboxMessage rowState;
            await using (var database = Context(connection))
            {
                rowState = await database.OutboxMessages.AsNoTracking().SingleAsync();
                Assert.NotNull(rowState.ProcessedAt);
                Assert.Equal(2, rowState.AttemptCount);
                Assert.Null(rowState.LastError);
            }

            var message = await broker.TryGetAsync(queue);
            Assert.NotNull(message);
            Assert.Equal(SocialGraphEventTypes.FriendRequestCreated, message.Value.Properties.Type);
            Assert.Equal(SocialGraphEventTypes.Producer, message.Value.Properties.AppId);
            Assert.Equal(rowState.EventId.ToString("D"), message.Value.Properties.MessageId);
            Assert.Null(await broker.TryGetAsync(queue));
            using var envelope = JsonDocument.Parse(message.Value.Body);
            var root = envelope.RootElement;
            Assert.Equal(rowState.EventId, root.GetProperty("eventId").GetGuid());
            Assert.Equal(SocialGraphEventTypes.FriendRequestCreated, root.GetProperty("eventType").GetString());
            Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(SocialGraphEventTypes.Producer, root.GetProperty("producer").GetString());
            Assert.Equal(rowState.AggregateId, root.GetProperty("aggregateId").GetGuid());
            Assert.Equal(1, root.GetProperty("aggregateVersion").GetInt64());
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("correlationId").GetString()));
            Assert.Equal(alice, root.GetProperty("payload").GetProperty("requesterId").GetGuid());
            Assert.Equal(bob, root.GetProperty("payload").GetProperty("addresseeId").GetGuid());
        }
        finally
        {
            await using var adminConnection = await RabbitMqTestBroker.ConnectWithRetryAsync(
                broker.Settings, "ourspace-social-graph-test-cleanup");
            await using var adminChannel = await adminConnection.CreateChannelAsync();
            await adminChannel.QueueDeleteAsync(queue, ifUnused: false, ifEmpty: false, noWait: false,
                cancellationToken: CancellationToken.None);
            await adminChannel.ExchangeDeleteAsync(exchange, ifUnused: false, noWait: false,
                cancellationToken: CancellationToken.None);
        }
    }

    private static GraphApi::OurSpace.SocialGraph.Api.GraphOutboxDispatcher Dispatcher(
        ServiceProvider provider, ISocialGraphEventPublisher publisher) =>
        new(provider.GetRequiredService<IServiceScopeFactory>(), publisher, TimeProvider.System,
            Options.Create(new GraphApi::OurSpace.SocialGraph.Api.GraphOutboxDispatchSettings { BatchSize = 10 }),
            NullLogger<GraphApi::OurSpace.SocialGraph.Api.GraphOutboxDispatcher>.Instance);

    private static SocialGraphBrokerSettings SocialGraphSettings(BrokerSettings broker, string exchange, int? port = null) => new()
    {
        Host = broker.Host,
        Port = port ?? broker.Port,
        VirtualHost = broker.VirtualHost,
        Username = broker.Username,
        Password = broker.Password,
        Tls = false,
        CaCertificatePath = string.Empty,
        Exchange = exchange,
    };

    private static SocialGraphDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<SocialGraphDbContext>().UseNpgsql(Pg.Test(connection)).Options);
}
