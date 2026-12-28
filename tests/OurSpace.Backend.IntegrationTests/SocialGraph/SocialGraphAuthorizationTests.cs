using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OurSpace.Hosting;
using OurSpace.SocialGraph.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class SocialGraphAuthorizationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task ServiceEvaluationReturnsAuthoritativeFriendshipAndBlockState()
    {
        var (_, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();
        var dave = Guid.NewGuid();
        var erin = Guid.NewGuid();
        foreach (var account in new[] { alice, bob, carol, dave, erin }) factory.Accounts.AddActiveAccount(account);
        using var aliceClient = factory.ClientFor(alice);
        using var bobClient = factory.ClientFor(bob);
        using var erinClient = factory.ClientFor(erin);

        var requestId = await SendRequestAsync(aliceClient, bob);
        using (var accept = await bobClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{requestId}/accept", null))
            Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        using (var block = await aliceClient.PostAsync($"/api/v1/social-graph/blocks/{carol}", null))
            Assert.Equal(HttpStatusCode.OK, block.StatusCode);
        using (var reverseBlock = await erinClient.PostAsync($"/api/v1/social-graph/blocks/{alice}", null))
            Assert.Equal(HttpStatusCode.OK, reverseBlock.StatusCode);

        using var service = factory.ServiceClientFor(
            ServiceAuthentication.ContentServiceClientId, ServiceAuthentication.SocialGraphAuthorizationScope);
        using var response = await service.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships",
            new { viewerId = alice, targetIds = new[] { bob, carol, dave, erin, alice, bob } });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(alice, json.RootElement.GetProperty("viewerId").GetGuid());
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(5, items.Count);

        AssertItem(items[0], bob, isFriend: true, blocked: false, canInteract: true);
        AssertItem(items[1], carol, isFriend: false, blocked: true, canInteract: false);
        AssertItem(items[2], dave, isFriend: false, blocked: false, canInteract: false);
        AssertItem(items[3], erin, isFriend: false, blocked: true, canInteract: false);
        AssertItem(items[4], alice, isFriend: false, blocked: false, canInteract: false);

        // Blocking removes the friendship, and the decision changes immediately for both directions.
        using (var block = await bobClient.PostAsync($"/api/v1/social-graph/blocks/{alice}", null))
            Assert.Equal(HttpStatusCode.OK, block.StatusCode);
        using var afterBlock = await service.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships",
            new { viewerId = alice, targetIds = new[] { bob } });
        Assert.Equal(HttpStatusCode.OK, afterBlock.StatusCode);
        using var afterJson = JsonDocument.Parse(await afterBlock.Content.ReadAsStringAsync());
        AssertItem(afterJson.RootElement.GetProperty("items")[0], bob, isFriend: false, blocked: true, canInteract: false);
    }

    [Fact]
    public async Task InternalAuthorizationRequiresReservedServiceClientAndScope()
    {
        var (_, factory) = await CreateHostAsync();
        await using var host = factory;
        var viewer = Guid.NewGuid();
        var target = Guid.NewGuid();
        var body = new { viewerId = viewer, targetIds = new[] { target } };

        using (var anonymous = factory.CreateClient())
        using (var response = await anonymous.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships", body))
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        using (var user = factory.ClientFor(viewer))
        using (var response = await user.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships", body))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using (var wrongScope = factory.ServiceClientFor(
            ServiceAuthentication.ContentServiceClientId, ServiceAuthentication.EligibilityScope))
        using (var response = await wrongScope.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships", body))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using (var unregistered = factory.ServiceClientFor(
            "ourspace-unregistered-service", ServiceAuthentication.SocialGraphAuthorizationScope))
        using (var response = await unregistered.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships", body))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        foreach (var clientId in new[]
                 {
                     ServiceAuthentication.ContentServiceClientId,
                     ServiceAuthentication.FeedServiceClientId,
                     ServiceAuthentication.MessagingServiceClientId,
                 })
        {
            using var allowed = factory.ServiceClientFor(
                clientId, ServiceAuthentication.SocialGraphAuthorizationScope);
            using var response = await allowed.PostAsJsonAsync(
                "/internal/v1/social-graph/authorization/relationships", body);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task InternalAuthorizationValidatesBatchShape()
    {
        var (_, factory) = await CreateHostAsync();
        await using var host = factory;
        using var service = factory.ServiceClientFor(
            ServiceAuthentication.FeedServiceClientId, ServiceAuthentication.SocialGraphAuthorizationScope);

        using (var emptyViewer = await service.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships",
            new { viewerId = Guid.Empty, targetIds = new[] { Guid.NewGuid() } }))
            Assert.Equal(HttpStatusCode.BadRequest, emptyViewer.StatusCode);

        using (var missingTargets = await service.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships",
            new { viewerId = Guid.NewGuid() }))
            Assert.Equal(HttpStatusCode.BadRequest, missingTargets.StatusCode);

        using (var emptyTarget = await service.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships",
            new { viewerId = Guid.NewGuid(), targetIds = new[] { Guid.Empty } }))
            Assert.Equal(HttpStatusCode.BadRequest, emptyTarget.StatusCode);

        using (var tooMany = await service.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships",
            new { viewerId = Guid.NewGuid(), targetIds = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray() }))
            Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);

        using var empty = await service.PostAsJsonAsync(
            "/internal/v1/social-graph/authorization/relationships",
            new { viewerId = Guid.NewGuid(), targetIds = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        using var emptyJson = JsonDocument.Parse(await empty.Content.ReadAsStringAsync());
        Assert.Equal(0, emptyJson.RootElement.GetProperty("items").GetArrayLength());
    }

    private async Task<(string Connection, SocialGraphApiFactory Factory)> CreateHostAsync()
    {
        var connection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var database = Context(connection)) await database.Database.MigrateAsync();
        return (connection, new SocialGraphApiFactory(connection));
    }

    private static SocialGraphDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<SocialGraphDbContext>().UseNpgsql(Pg.Test(connection)).Options);

    private static async Task<Guid> SendRequestAsync(HttpClient client, Guid addresseeId)
    {
        using var response = await client.PostAsJsonAsync(
            "/api/v1/social-graph/friend-requests", new { addresseeId });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("requestId").GetGuid();
    }

    private static void AssertItem(
        JsonElement item, Guid targetId, bool isFriend, bool blocked, bool canInteract)
    {
        Assert.Equal(targetId, item.GetProperty("targetId").GetGuid());
        Assert.Equal(isFriend, item.GetProperty("isFriend").GetBoolean());
        Assert.Equal(blocked, item.GetProperty("blockedEitherWay").GetBoolean());
        Assert.Equal(canInteract, item.GetProperty("canInteract").GetBoolean());
    }
}
