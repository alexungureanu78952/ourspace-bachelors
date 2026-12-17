using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OurSpace.SocialGraph.Application;
using OurSpace.SocialGraph.Domain;
using OurSpace.SocialGraph.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class SocialGraphApiTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task FriendRequestsArePrivateAndReverseRequestsAutoAccept()
    {
        var (connection, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();
        foreach (var account in new[] { alice, bob, carol }) factory.Accounts.AddActiveAccount(account);
        using var aliceClient = factory.ClientFor(alice);
        using var bobClient = factory.ClientFor(bob);
        using var carolClient = factory.ClientFor(carol);

        using var sent = await aliceClient.PostAsJsonAsync(
            "/api/v1/social-graph/friend-requests", new { addresseeId = bob });
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        using var sentJson = JsonDocument.Parse(await sent.Content.ReadAsStringAsync());
        var requestId = sentJson.RootElement.GetProperty("requestId").GetGuid();
        Assert.Equal("pending", sentJson.RootElement.GetProperty("status").GetString());

        using (var repeat = await aliceClient.PostAsJsonAsync(
            "/api/v1/social-graph/friend-requests", new { addresseeId = bob }))
        {
            Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
            using var json = JsonDocument.Parse(await repeat.Content.ReadAsStringAsync());
            Assert.Equal(requestId, json.RootElement.GetProperty("requestId").GetGuid());
        }

        Assert.Equal(1, await JsonCountAsync(aliceClient, "/api/v1/social-graph/friend-requests/outgoing"));
        Assert.Equal(1, await JsonCountAsync(bobClient, "/api/v1/social-graph/friend-requests/incoming"));
        Assert.Equal(0, await JsonCountAsync(carolClient, "/api/v1/social-graph/friend-requests/incoming"));
        Assert.Equal(0, await JsonCountAsync(carolClient, "/api/v1/social-graph/friend-requests/outgoing"));
        Assert.Equal(0, await JsonCountAsync(carolClient, "/api/v1/social-graph/friends"));

        using (var foreignAccept = await carolClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{requestId}/accept", null))
            Assert.Equal(HttpStatusCode.NotFound, foreignAccept.StatusCode);
        using (var foreignDecline = await carolClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{requestId}/decline", null))
            Assert.Equal(HttpStatusCode.NotFound, foreignDecline.StatusCode);
        using (var foreignCancel = await carolClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{requestId}/cancel", null))
            Assert.Equal(HttpStatusCode.NotFound, foreignCancel.StatusCode);

        // The reverse request does not create a second pending row: it accepts the existing request.
        using (var reverse = await bobClient.PostAsJsonAsync(
            "/api/v1/social-graph/friend-requests", new { addresseeId = alice }))
        {
            Assert.Equal(HttpStatusCode.OK, reverse.StatusCode);
            using var json = JsonDocument.Parse(await reverse.Content.ReadAsStringAsync());
            Assert.Equal("accepted", json.RootElement.GetProperty("status").GetString());
            Assert.Equal(requestId, json.RootElement.GetProperty("requestId").GetGuid());
            Assert.NotEqual(Guid.Empty, json.RootElement.GetProperty("friendshipId").GetGuid());
        }

        Assert.Equal(0, await JsonCountAsync(bobClient, "/api/v1/social-graph/friend-requests/incoming"));
        Assert.Equal(1, await JsonCountAsync(aliceClient, "/api/v1/social-graph/friends"));
        Assert.Equal(1, await JsonCountAsync(bobClient, "/api/v1/social-graph/friends"));

        using (var alreadyFriends = await aliceClient.PostAsJsonAsync(
            "/api/v1/social-graph/friend-requests", new { addresseeId = bob }))
            Assert.Equal(HttpStatusCode.Conflict, alreadyFriends.StatusCode);
        using (var staleAccept = await bobClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{requestId}/accept", null))
            Assert.Equal(HttpStatusCode.Conflict, staleAccept.StatusCode);

        using (var remove = await bobClient.DeleteAsync($"/api/v1/social-graph/friends/{alice}"))
            Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
        Assert.Equal(0, await JsonCountAsync(aliceClient, "/api/v1/social-graph/friends"));
        using (var removeAgain = await bobClient.DeleteAsync($"/api/v1/social-graph/friends/{alice}"))
            Assert.Equal(HttpStatusCode.NoContent, removeAgain.StatusCode);

        await using var database = Context(connection);
        var events = await database.OutboxMessages.AsNoTracking().OrderBy(item => item.OccurredAt).ToListAsync();
        Assert.Equal(
            [
                SocialGraphEventTypes.FriendRequestCreated,
                SocialGraphEventTypes.FriendshipEstablished,
                SocialGraphEventTypes.FriendshipRemoved,
            ],
            events.Select(item => item.EventType).ToArray());
        Assert.Equal([1L, 1L, 2L], events.Select(item => item.AggregateVersion).ToArray());
        var established = events[1];
        Assert.Equal(SocialGraphEventTypes.Producer, established.Producer);
        Assert.Equal(SocialGraphEventTypes.SchemaVersion, established.SchemaVersion);
        Assert.Null(established.ProcessedAt);
        Assert.Equal(1, await database.FriendRequests.CountAsync(item => item.Status == FriendRequestStatus.Accepted));
    }

    [Fact]
    public async Task RelationshipBatchReturnsCallerVisibleStateForSearchResults()
    {
        var (_, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();
        var dave = Guid.NewGuid();
        var eve = Guid.NewGuid();
        foreach (var account in new[] { alice, bob, carol, dave, eve })
            factory.Accounts.AddActiveAccount(account);
        using var aliceClient = factory.ClientFor(alice);
        using var bobClient = factory.ClientFor(bob);
        using var carolClient = factory.ClientFor(carol);
        using var daveClient = factory.ClientFor(dave);

        var outgoingId = await SendRequestAsync(aliceClient, bob);
        var incomingId = await SendRequestAsync(carolClient, alice);
        var daveRequest = await SendRequestAsync(aliceClient, dave);
        using (var accept = await daveClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{daveRequest}/accept", null))
            Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        using (var block = await aliceClient.PostAsync($"/api/v1/social-graph/blocks/{eve}", null))
            Assert.Equal(HttpStatusCode.OK, block.StatusCode);

        using var batch = await aliceClient.PostAsJsonAsync(
            "/api/v1/social-graph/relationships/batch",
            new { accountIds = new[] { bob, carol, dave, eve, bob } });
        Assert.Equal(HttpStatusCode.OK, batch.StatusCode);
        var body = await batch.Content.ReadAsStringAsync();
        Assert.DoesNotContain("blockedMe", body, StringComparison.OrdinalIgnoreCase);
        using var json = JsonDocument.Parse(body);
        var items = json.RootElement.EnumerateArray().ToList();
        Assert.Equal(4, items.Count);

        Assert.Equal(bob, items[0].GetProperty("userId").GetGuid());
        Assert.True(items[0].GetProperty("pendingOutgoing").GetBoolean());
        Assert.False(items[0].GetProperty("pendingIncoming").GetBoolean());
        Assert.Equal(outgoingId, items[0].GetProperty("pendingRequestId").GetGuid());
        Assert.False(items[0].GetProperty("isFriend").GetBoolean());
        Assert.False(items[0].GetProperty("blockedByMe").GetBoolean());

        Assert.Equal(carol, items[1].GetProperty("userId").GetGuid());
        Assert.True(items[1].GetProperty("pendingIncoming").GetBoolean());
        Assert.Equal(incomingId, items[1].GetProperty("pendingRequestId").GetGuid());

        Assert.Equal(dave, items[2].GetProperty("userId").GetGuid());
        Assert.True(items[2].GetProperty("isFriend").GetBoolean());
        Assert.Equal(JsonValueKind.Null, items[2].GetProperty("pendingRequestId").ValueKind);

        Assert.Equal(eve, items[3].GetProperty("userId").GetGuid());
        Assert.True(items[3].GetProperty("blockedByMe").GetBoolean());

        using var empty = await aliceClient.PostAsJsonAsync(
            "/api/v1/social-graph/relationships/batch", new { accountIds = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        using var emptyJson = JsonDocument.Parse(await empty.Content.ReadAsStringAsync());
        Assert.Equal(0, emptyJson.RootElement.GetArrayLength());

        using var tooMany = await aliceClient.PostAsJsonAsync(
            "/api/v1/social-graph/relationships/batch",
            new { accountIds = Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToArray() });
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        using var emptyId = await aliceClient.PostAsJsonAsync(
            "/api/v1/social-graph/relationships/batch", new { accountIds = new[] { Guid.Empty } });
        Assert.Equal(HttpStatusCode.BadRequest, emptyId.StatusCode);
        using var missing = await aliceClient.PostAsJsonAsync(
            "/api/v1/social-graph/relationships/batch", new { });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        using var anonymous = factory.CreateClient();
        using var unauthenticated = await anonymous.PostAsJsonAsync(
            "/api/v1/social-graph/relationships/batch", new { accountIds = new[] { bob } });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
    }

    [Fact]
    public async Task DeclineAndCancelRequireTheRightParticipant()
    {
        var (_, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();
        foreach (var account in new[] { alice, bob, carol }) factory.Accounts.AddActiveAccount(account);
        using var aliceClient = factory.ClientFor(alice);
        using var bobClient = factory.ClientFor(bob);
        using var carolClient = factory.ClientFor(carol);

        var requestId = await SendRequestAsync(aliceClient, bob);
        using (var cancelByAddressee = await bobClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{requestId}/cancel", null))
            Assert.Equal(HttpStatusCode.NotFound, cancelByAddressee.StatusCode);
        using (var declineByRequester = await aliceClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{requestId}/decline", null))
            Assert.Equal(HttpStatusCode.NotFound, declineByRequester.StatusCode);
        using (var cancel = await aliceClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{requestId}/cancel", null))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
            using var json = JsonDocument.Parse(await cancel.Content.ReadAsStringAsync());
            Assert.Equal("cancelled", json.RootElement.GetProperty("status").GetString());
        }

        var secondId = await SendRequestAsync(aliceClient, bob);
        using (var decline = await bobClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{secondId}/decline", null))
        {
            Assert.Equal(HttpStatusCode.OK, decline.StatusCode);
            using var json = JsonDocument.Parse(await decline.Content.ReadAsStringAsync());
            Assert.Equal("declined", json.RootElement.GetProperty("status").GetString());
        }

        using (var afterDecision = await bobClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{secondId}/accept", null))
            Assert.Equal(HttpStatusCode.Conflict, afterDecision.StatusCode);
        Assert.Equal(0, await JsonCountAsync(bobClient, "/api/v1/social-graph/friend-requests/incoming"));
        Assert.Equal(0, await JsonCountAsync(aliceClient, "/api/v1/social-graph/friend-requests/outgoing"));
        Assert.Equal(0, await JsonCountAsync(carolClient, "/api/v1/social-graph/friends"));
    }

    [Fact]
    public async Task BlockingIsPrivateCancelsRelationshipsAndBlocksBothDirections()
    {
        var (connection, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();
        foreach (var account in new[] { alice, bob, carol }) factory.Accounts.AddActiveAccount(account);
        using var aliceClient = factory.ClientFor(alice);
        using var bobClient = factory.ClientFor(bob);
        using var carolClient = factory.ClientFor(carol);

        var requestId = await SendRequestAsync(aliceClient, bob);
        using (var accept = await bobClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{requestId}/accept", null))
            Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        Assert.Equal(1, await JsonCountAsync(aliceClient, "/api/v1/social-graph/friends"));

        using (var block = await aliceClient.PostAsync($"/api/v1/social-graph/blocks/{bob}", null))
        {
            Assert.Equal(HttpStatusCode.OK, block.StatusCode);
            using var json = JsonDocument.Parse(await block.Content.ReadAsStringAsync());
            var blockId = json.RootElement.GetProperty("blockId").GetGuid();
            using var repeat = await aliceClient.PostAsync($"/api/v1/social-graph/blocks/{bob}", null);
            using var repeated = JsonDocument.Parse(await repeat.Content.ReadAsStringAsync());
            Assert.Equal(blockId, repeated.RootElement.GetProperty("blockId").GetGuid());
        }

        Assert.Equal(0, await JsonCountAsync(aliceClient, "/api/v1/social-graph/friends"));
        Assert.Equal(0, await JsonCountAsync(bobClient, "/api/v1/social-graph/friends"));
        Assert.Equal(1, await JsonCountAsync(aliceClient, "/api/v1/social-graph/blocks"));
        Assert.Equal(0, await JsonCountAsync(bobClient, "/api/v1/social-graph/blocks"));

        using (var relationship = await bobClient.GetAsync($"/api/v1/social-graph/relationships/{alice}"))
        {
            Assert.Equal(HttpStatusCode.OK, relationship.StatusCode);
            var body = await relationship.Content.ReadAsStringAsync();
            Assert.DoesNotContain("blockedMe", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"blockedByMe\":true", body, StringComparison.OrdinalIgnoreCase);
        }

        using (var fromBlocked = await bobClient.PostAsJsonAsync(
            "/api/v1/social-graph/friend-requests", new { addresseeId = alice }))
            Assert.Equal(HttpStatusCode.Forbidden, fromBlocked.StatusCode);
        using (var fromBlocker = await aliceClient.PostAsJsonAsync(
            "/api/v1/social-graph/friend-requests", new { addresseeId = bob }))
            Assert.Equal(HttpStatusCode.Forbidden, fromBlocker.StatusCode);

        using (var unblock = await aliceClient.DeleteAsync($"/api/v1/social-graph/blocks/{bob}"))
            Assert.Equal(HttpStatusCode.NoContent, unblock.StatusCode);
        Assert.Equal(0, await JsonCountAsync(aliceClient, "/api/v1/social-graph/friends"));

        // Unblocking does not restore the friendship, but a fresh request is possible again.
        var newRequest = await SendRequestAsync(bobClient, alice);
        using (var accept = await aliceClient.PostAsync(
            $"/api/v1/social-graph/friend-requests/{newRequest}/accept", null))
            Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        Assert.Equal(1, await JsonCountAsync(bobClient, "/api/v1/social-graph/friends"));

        // Blocking a pending request cancels it as well.
        var pending = await SendRequestAsync(aliceClient, carol);
        using (var blockCarol = await aliceClient.PostAsync($"/api/v1/social-graph/blocks/{carol}", null))
            Assert.Equal(HttpStatusCode.OK, blockCarol.StatusCode);
        Assert.Equal(0, await JsonCountAsync(carolClient, "/api/v1/social-graph/friend-requests/incoming"));

        await using var database = Context(connection);
        var cancelled = await database.FriendRequests.AsNoTracking().SingleAsync(item => item.Id == pending);
        Assert.Equal(FriendRequestStatus.Cancelled, cancelled.Status);
        var cancelEvents = await database.OutboxMessages.AsNoTracking()
            .Where(item => item.EventType == SocialGraphEventTypes.FriendRequestCancelled)
            .ToListAsync();
        var cancelEvent = cancelEvents.Single(item => item.Payload.Contains(pending.ToString(), StringComparison.Ordinal));
        using var payload = JsonDocument.Parse(cancelEvent.Payload);
        Assert.Equal("blocked", payload.RootElement.GetProperty("reason").GetString());
        Assert.Equal(2, cancelEvent.AggregateVersion);
    }

    [Fact]
    public async Task InactiveTargetsAndIdentityOutagesAreDeniedFailClosed()
    {
        var (connection, factory) = await CreateHostAsync();
        await using var host = factory;
        var caller = Guid.NewGuid();
        var initialTarget = Guid.NewGuid();
        factory.Accounts.AddActiveAccount(caller);
        factory.Accounts.AddActiveAccount(initialTarget);
        using var client = factory.ClientFor(caller);

        var suspended = Guid.NewGuid();
        factory.Accounts.SetAccount(suspended, "Suspended", 2, eligible: false);
        var unconfirmed = Guid.NewGuid();
        factory.Accounts.SetAccount(unconfirmed, "Active", 1, eligible: false);
        var deletionRequested = Guid.NewGuid();
        factory.Accounts.SetAccount(deletionRequested, "DeletionRequested", 3, eligible: false);

        foreach (var target in new[] { suspended, unconfirmed, deletionRequested, Guid.NewGuid(), caller })
        {
            using var response = await client.PostAsJsonAsync(
                "/api/v1/social-graph/friend-requests", new { addresseeId = target });
            Assert.Equal(target == caller ? HttpStatusCode.BadRequest : HttpStatusCode.NotFound, response.StatusCode);
        }

        factory.Accounts.SetCaller(caller, eligible: false);
        using (var ineligible = await client.GetAsync("/api/v1/social-graph/friends"))
            Assert.Equal(HttpStatusCode.Unauthorized, ineligible.StatusCode);
        factory.Accounts.SetCaller(caller, eligible: true);

        factory.Accounts.Unavailable = true;
        using (var callerOutage = await client.GetAsync("/api/v1/social-graph/friends"))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, callerOutage.StatusCode);
        factory.Accounts.SetCaller(caller, eligible: true);
        factory.Accounts.Unavailable = false;

        // Restore the caller's eligibility for target checks and prove the target outage is also fail-closed.
        factory.Accounts.Unavailable = true;
        using (var targetOutage = await client.PostAsJsonAsync(
            "/api/v1/social-graph/friend-requests", new { addresseeId = initialTarget }))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, targetOutage.StatusCode);

        await using var database = Context(connection);
        Assert.Equal(0, await database.FriendRequests.CountAsync());
        Assert.Equal(0, await database.OutboxMessages.CountAsync());

        using var anonymous = factory.CreateClient();
        using var unauthorized = await anonymous.GetAsync("/api/v1/social-graph/friends");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
    }

    [Fact]
    public async Task StateAndOutboxRollBackTogetherWhenOutboxInsertFails()
    {
        var connection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var setup = Context(connection)) await setup.Database.MigrateAsync();
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var accounts = new TestIdentityAccountClient();
        accounts.AddActiveAccount(alice);
        accounts.AddActiveAccount(bob);
        var trigger = "test_fail_graph_outbox_" + alice.ToString("N");
        await using (var setup = Context(connection))
        {
            var createTrigger = "CREATE FUNCTION \"" + trigger + "\"() RETURNS trigger AS $$ " +
                "BEGIN RAISE EXCEPTION 'forced outbox failure'; END $$ LANGUAGE plpgsql;" +
                " CREATE TRIGGER \"" + trigger + "\" BEFORE INSERT ON \"GraphOutboxMessages\" FOR EACH ROW EXECUTE FUNCTION \"" + trigger + "\"();";
            await setup.Database.ExecuteSqlRawAsync(createTrigger);
        }

        try
        {
            await using (var database = Context(connection))
            {
                var operations = new GraphOperations(
                    new EfGraphStore(database), new FixedCurrentUser(alice, 1), accounts, TimeProvider.System);
                await Assert.ThrowsAsync<DbUpdateException>(() =>
                    operations.SendFriendRequestAsync(bob, CancellationToken.None));
            }

            await using var verification = Context(connection);
            Assert.Equal(0, await verification.FriendRequests.CountAsync());
            Assert.Equal(0, await verification.OutboxMessages.CountAsync());
        }
        finally
        {
            await using var cleanup = Context(connection);
            var dropTrigger = "DROP TRIGGER IF EXISTS \"" + trigger + "\" ON \"GraphOutboxMessages\"; " +
                "DROP FUNCTION IF EXISTS \"" + trigger + "\"();";
            await cleanup.Database.ExecuteSqlRawAsync(dropTrigger);
        }
    }

    [Fact]
    public async Task ConcurrentReverseRequestsAndBlockRaceSerializePerPair()
    {
        var (connection, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        factory.Accounts.AddActiveAccount(alice);
        factory.Accounts.AddActiveAccount(bob);
        using var aliceClient = factory.ClientFor(alice);
        using var bobClient = factory.ClientFor(bob);

        var responses = await Task.WhenAll(
            aliceClient.PostAsJsonAsync("/api/v1/social-graph/friend-requests", new { addresseeId = bob }),
            bobClient.PostAsJsonAsync("/api/v1/social-graph/friend-requests", new { addresseeId = alice }));
        foreach (var response in responses) Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var statuses = new List<string>();
        foreach (var response in responses)
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            statuses.Add(json.RootElement.GetProperty("status").GetString()!);
        }

        Assert.Equal(1, statuses.Count(status => status == "pending"));
        Assert.Equal(1, statuses.Count(status => status == "accepted"));
        Assert.Equal(1, await JsonCountAsync(aliceClient, "/api/v1/social-graph/friends"));
        await using (var database = Context(connection))
        {
            Assert.Equal(0, await database.FriendRequests.CountAsync(item => item.Status == FriendRequestStatus.Pending));
            Assert.Equal(1, await database.FriendRequests.CountAsync(item => item.Status == FriendRequestStatus.Accepted));
            await database.UserBlocks.ExecuteDeleteAsync();
            await database.Friendships.ExecuteDeleteAsync();
            await database.FriendRequests.ExecuteDeleteAsync();
        }

        var blockAndSend = await Task.WhenAll(
            aliceClient.PostAsync($"/api/v1/social-graph/blocks/{bob}", null),
            bobClient.PostAsJsonAsync("/api/v1/social-graph/friend-requests", new { addresseeId = alice }));
        Assert.Equal(HttpStatusCode.OK, blockAndSend[0].StatusCode);
        Assert.Contains(blockAndSend[1].StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Forbidden });
        await using var verification = Context(connection);
        Assert.Equal(1, await verification.UserBlocks.CountAsync());
        Assert.Equal(0, await verification.FriendRequests.CountAsync(item => item.Status == FriendRequestStatus.Pending));
        Assert.Equal(0, await verification.Friendships.CountAsync());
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

    private static async Task<int> JsonCountAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetArrayLength();
    }
}
