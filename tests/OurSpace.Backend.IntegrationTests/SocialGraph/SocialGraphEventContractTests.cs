using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OurSpace.SocialGraph.Application;
using OurSpace.SocialGraph.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class SocialGraphEventContractTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task EmittedEventsMatchPublishedContractSchemas()
    {
        var connection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var database = Context(connection)) await database.Database.MigrateAsync();
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();
        var accounts = new TestIdentityAccountClient();
        accounts.AddActiveAccount(alice);
        accounts.AddActiveAccount(bob);
        accounts.AddActiveAccount(carol);
        await using var provider = Provider(connection);

        async Task RunVoid(Guid userId, Func<GraphOperations, Task> operation)
        {
            using var scope = provider.CreateScope();
            var database = scope.ServiceProvider.GetRequiredService<SocialGraphDbContext>();
            var operations = new GraphOperations(
                new EfGraphStore(database), new FixedCurrentUser(userId, 1), accounts, TimeProvider.System);
            await operation(operations);
        }

        async Task<T> Run<T>(Guid userId, Func<GraphOperations, Task<T>> operation)
        {
            using var scope = provider.CreateScope();
            var database = scope.ServiceProvider.GetRequiredService<SocialGraphDbContext>();
            var operations = new GraphOperations(
                new EfGraphStore(database), new FixedCurrentUser(userId, 1), accounts, TimeProvider.System);
            return await operation(operations);
        }

        var first = await Run(alice, operations => operations.SendFriendRequestAsync(bob, CancellationToken.None));
        await Run(bob, operations => operations.DeclineRequestAsync(first.RequestId, CancellationToken.None));
        var second = await Run(alice, operations => operations.SendFriendRequestAsync(bob, CancellationToken.None));
        await Run(alice, operations => operations.CancelRequestAsync(second.RequestId, CancellationToken.None));
        var third = await Run(alice, operations => operations.SendFriendRequestAsync(bob, CancellationToken.None));
        await Run(bob, operations => operations.AcceptRequestAsync(third.RequestId, CancellationToken.None));
        await RunVoid(alice, operations => operations.RemoveFriendAsync(bob, CancellationToken.None));
        await Run(alice, operations => operations.SendFriendRequestAsync(carol, CancellationToken.None));
        await Run(alice, operations => operations.BlockUserAsync(carol, CancellationToken.None));
        await RunVoid(alice, operations => operations.UnblockUserAsync(carol, CancellationToken.None));

        var directory = FindContractsDirectory();
        using var catalogDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "catalog.json")));
        var catalog = catalogDocument.RootElement;
        Assert.Equal(1, catalog.GetProperty("schemaVersion").GetInt32());
        var envelopeSchema = LoadSchemaElement(directory, catalog.GetProperty("envelope").GetString()!);
        var eventSchemas = catalog.GetProperty("events").EnumerateObject().ToDictionary(
            entry => entry.Name,
            entry => LoadSchemaElement(directory, entry.Value.GetProperty("schema").GetString()!));

        await using var verification = Context(connection);
        var rows = await verification.OutboxMessages.AsNoTracking()
            .OrderBy(item => item.OccurredAt)
            .ThenBy(item => item.EventId)
            .ToListAsync();
        Assert.Equal(
            eventSchemas.Keys.Order(StringComparer.Ordinal).ToArray(),
            rows.Select(row => row.EventType).Distinct().Order(StringComparer.Ordinal).ToArray());

        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        foreach (var row in rows)
        {
            Assert.True(eventSchemas.TryGetValue(row.EventType, out var payloadSchema));
            Assert.Equal(row.EventType, payloadSchema.GetProperty("x-eventType").GetString());
            using var payload = JsonDocument.Parse(row.Payload);
            JsonSchemaAssert.Validate(payloadSchema, payload.RootElement);

            var envelope = new SocialGraphEventEnvelope(
                row.EventId, row.EventType, row.SchemaVersion, row.Producer, row.AggregateId,
                row.AggregateVersion, row.OccurredAt, row.CorrelationId, row.CausationId,
                payload.RootElement.Clone());
            using var encoded = JsonDocument.Parse(JsonSerializer.Serialize(envelope, web));
            JsonSchemaAssert.Validate(envelopeSchema, encoded.RootElement);
        }

        // Contract fixtures must reject malformed events, not merely accept happy-path payloads.
        using var missingEnvelopeFields = JsonDocument.Parse("{}");
        Assert.Throws<InvalidOperationException>(() =>
            JsonSchemaAssert.Validate(envelopeSchema, missingEnvelopeFields.RootElement));
        using var extraPayloadField = JsonDocument.Parse(
            $$"""{"requestId":"{{Guid.NewGuid()}}","requesterId":"{{alice}}","addresseeId":"{{bob}}","extra":true}""");
        Assert.Throws<InvalidOperationException>(() =>
            JsonSchemaAssert.Validate(eventSchemas[SocialGraphEventTypes.FriendRequestCreated], extraPayloadField.RootElement));
    }

    private static string FindContractsDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "contracts", "social-graph", "events");
            if (Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("contracts/social-graph/events was not found above the test output directory.");
    }

    private static JsonElement LoadSchemaElement(string directory, string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, file)));
        return document.RootElement.Clone();
    }

    private static ServiceProvider Provider(string connection)
    {
        var services = new ServiceCollection();
        services.AddDbContext<SocialGraphDbContext>(options => options.UseNpgsql(connection));
        return services.BuildServiceProvider();
    }

    private static SocialGraphDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<SocialGraphDbContext>().UseNpgsql(Pg.Test(connection)).Options);
}
