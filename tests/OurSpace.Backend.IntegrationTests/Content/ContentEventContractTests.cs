using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OurSpace.Content.Application;
using OurSpace.Content.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class ContentEventContractTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task EmittedEventsMatchPublishedContractSchemas()
    {
        var connection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var database = Context(connection)) await database.Database.MigrateAsync();
        await using var factory = new ContentApiFactory(connection);
        var alice = Guid.NewGuid();
        factory.Accounts.AddActiveAccount(alice);
        using var client = factory.ClientFor(alice);

        using var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/content/posts");
        createRequest.Headers.TryAddWithoutValidation("Idempotency-Key", "contract-create");
        createRequest.Content = JsonContent.Create(new { title = "Contract", body = "Body", audience = "public" });
        using var createdResponse = await client.SendAsync(createRequest);
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var post = await createdResponse.Content.ReadFromJsonAsync<PostResponse>();
        Assert.NotNull(post);

        using var updateRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/content/posts/{post.Id}");
        updateRequest.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        updateRequest.Content = JsonContent.Create(new { title = "Contract", body = "Edited", audience = "friends" });
        using var updatedResponse = await client.SendAsync(updateRequest);
        Assert.Equal(HttpStatusCode.OK, updatedResponse.StatusCode);
        using var deletedResponse = await client.DeleteAsync($"/api/v1/content/posts/{post.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deletedResponse.StatusCode);

        var directory = FindContractsDirectory();
        using var catalogDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "catalog.json")));
        var catalog = catalogDocument.RootElement;
        var envelopeSchema = LoadSchemaElement(directory, catalog.GetProperty("envelope").GetString()!);
        var eventSchemas = catalog.GetProperty("events").EnumerateObject().ToDictionary(
            entry => entry.Name,
            entry => LoadSchemaElement(directory, entry.Value.GetProperty("schema").GetString()!));

        await using var verification = Context(connection);
        var rows = await verification.OutboxMessages.AsNoTracking()
            .OrderBy(item => item.AggregateVersion)
            .ThenBy(item => item.EventId)
            .ToListAsync();
        Assert.Equal(
            [ContentEventTypes.PostCreated, ContentEventTypes.PostUpdated, ContentEventTypes.PostDeleted],
            rows.Select(row => row.EventType).ToArray());
        Assert.Equal([1L, 2L, 3L], rows.Select(row => row.AggregateVersion).ToArray());

        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        foreach (var row in rows)
        {
            Assert.True(eventSchemas.TryGetValue(row.EventType, out var payloadSchema));
            Assert.Equal(row.EventType, payloadSchema.GetProperty("x-eventType").GetString());
            using var payload = JsonDocument.Parse(row.Payload);
            JsonSchemaAssert.Validate(payloadSchema, payload.RootElement);
            Assert.False(payload.RootElement.TryGetProperty("body", out _));

            var envelope = new ContentEventEnvelope(
                row.EventId, row.EventType, row.SchemaVersion, row.Producer, row.AggregateId,
                row.AggregateVersion, row.OccurredAt, row.CorrelationId, row.CausationId,
                payload.RootElement.Clone());
            using var encoded = JsonDocument.Parse(JsonSerializer.Serialize(envelope, web));
            JsonSchemaAssert.Validate(envelopeSchema, encoded.RootElement);
        }
    }

    private static string FindContractsDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "contracts", "content", "events");
            if (Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("contracts/content/events was not found above the test output directory.");
    }

    private static JsonElement LoadSchemaElement(string directory, string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, file)));
        return document.RootElement.Clone();
    }

    private static ContentDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<ContentDbContext>().UseNpgsql(Pg.Test(connection)).Options);
}
