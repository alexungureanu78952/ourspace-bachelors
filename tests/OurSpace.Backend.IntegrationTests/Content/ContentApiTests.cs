using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OurSpace.Content.Application;
using OurSpace.Content.Domain;
using OurSpace.Content.Infrastructure;
using OurSpace.Hosting;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class ContentApiTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task OwnerCreatesReplaysEditsAndDeletesPostWithTransactionalOutboxEvents()
    {
        var (connection, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        factory.Accounts.AddActiveAccount(alice);
        using var client = factory.ClientFor(alice);

        using var created = await CreatePostAsync(client, "Hello world", "public", "  First  ", "create-1");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("\"1\"", created.Headers.ETag?.Tag);
        var post = await created.Content.ReadFromJsonAsync<PostResponse>();
        Assert.NotNull(post);
        Assert.Equal(alice, post.AuthorId);
        Assert.Equal("First", post.Title);
        Assert.Equal("Hello world", post.Body);
        Assert.Equal("public", post.Audience);
        Assert.Equal("active", post.Status);
        Assert.Equal(1, post.Version);
        Assert.Null(post.EditedAt);
        Assert.Empty(post.Attachments);
        Assert.Equal($"/api/v1/content/posts/{post.Id}", created.Headers.Location?.OriginalString);

        using (var replay = await CreatePostAsync(client, "Hello world", "public", "  First  ", "create-1"))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.True(replay.Headers.TryGetValues("Idempotency-Replayed", out var values) &&
                values.Contains("true"));
            var replayed = await replay.Content.ReadFromJsonAsync<PostResponse>();
            Assert.Equal(post.Id, replayed!.Id);
        }

        using (var reused = await CreatePostAsync(client, "Different body", "public", "First", "create-1"))
        {
            Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
            using var error = JsonDocument.Parse(await reused.Content.ReadAsStringAsync());
            Assert.Equal("IDEMPOTENCY_KEY_REUSED", error.RootElement.GetProperty("code").GetString());
        }

        using (var missingKey = await client.PostAsJsonAsync(
            "/api/v1/content/posts", new { body = "No key", audience = "public" }))
            Assert.Equal(HttpStatusCode.BadRequest, missingKey.StatusCode);
        using (var invalidBody = await CreatePostAsync(client, " ", "public", null, "invalid-body"))
            Assert.Equal(HttpStatusCode.BadRequest, invalidBody.StatusCode);
        using (var invalidAudience = await CreatePostAsync(client, "Body", "followers", null, "invalid-audience"))
            Assert.Equal(HttpStatusCode.BadRequest, invalidAudience.StatusCode);
        using (var tooLongTitle = await CreatePostAsync(client, "Body", "public", new string('t', 121), "invalid-title"))
            Assert.Equal(HttpStatusCode.BadRequest, tooLongTitle.StatusCode);
        using (var tooLongBody = await CreatePostAsync(client, new string('b', 2001), "public", null, "invalid-long-body"))
            Assert.Equal(HttpStatusCode.BadRequest, tooLongBody.StatusCode);
        using (var withAttachment = await CreatePostAsync(
            client, "Body", "public", null, "invalid-attachment", new[] { new { mediaId = Guid.NewGuid(), alt = "x" } }))
            Assert.Equal(HttpStatusCode.BadRequest, withAttachment.StatusCode);

        using (var wrongVersion = await UpdatePostAsync(client, post.Id, "Edit", "friends", "\"2\""))
            Assert.Equal(HttpStatusCode.PreconditionFailed, wrongVersion.StatusCode);
        using (var missingVersion = await client.PutAsJsonAsync(
            $"/api/v1/content/posts/{post.Id}", new { body = "Edit", audience = "friends" }))
            Assert.Equal(HttpStatusCode.PreconditionRequired, missingVersion.StatusCode);
        using (var edited = await UpdatePostAsync(client, post.Id, "Edited body", "friends", "\"1\"", "Edited"))
        {
            Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
            Assert.Equal("\"2\"", edited.Headers.ETag?.Tag);
            var updated = await edited.Content.ReadFromJsonAsync<PostResponse>();
            Assert.Equal("Edited", updated!.Title);
            Assert.Equal("Edited body", updated.Body);
            Assert.Equal("friends", updated.Audience);
            Assert.Equal(2, updated.Version);
            Assert.NotNull(updated.EditedAt);
        }

        using (var noChange = await UpdatePostAsync(client, post.Id, "Edited body", "friends", "\"2\"", "Edited"))
        {
            Assert.Equal(HttpStatusCode.OK, noChange.StatusCode);
            var unchanged = await noChange.Content.ReadFromJsonAsync<PostResponse>();
            Assert.Equal(2, unchanged!.Version);
        }

        using (var deleted = await client.DeleteAsync($"/api/v1/content/posts/{post.Id}"))
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using (var deletedAgain = await client.DeleteAsync($"/api/v1/content/posts/{post.Id}"))
            Assert.Equal(HttpStatusCode.NoContent, deletedAgain.StatusCode);
        using (var hidden = await client.GetAsync($"/api/v1/content/posts/{post.Id}"))
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        var otherAccount = Guid.NewGuid();
        factory.Accounts.AddActiveAccount(otherAccount);
        using var otherClient = factory.ClientFor(otherAccount);
        using (var foreignDelete = await otherClient.DeleteAsync($"/api/v1/content/posts/{post.Id}"))
            Assert.Equal(HttpStatusCode.NotFound, foreignDelete.StatusCode);
        using (var foreignGet = await otherClient.GetAsync($"/api/v1/content/posts/{post.Id}"))
            Assert.Equal(HttpStatusCode.NotFound, foreignGet.StatusCode);
        var unauthenticatedAccount = Guid.NewGuid();
        using var unauthenticatedClient = factory.ClientFor(unauthenticatedAccount);
        using (var ineligibleCreate = await CreatePostAsync(unauthenticatedClient, "Other", "public", null, "other-key"))
            Assert.Equal(HttpStatusCode.Unauthorized, ineligibleCreate.StatusCode);

        await using var database = Context(connection);
        var row = await database.Posts.AsNoTracking().SingleAsync(item => item.Id == post.Id);
        Assert.Equal(PostStatus.Deleted, row.Status);
        Assert.Equal(3, row.Version);
        var events = await database.OutboxMessages.AsNoTracking().OrderBy(item => item.OccurredAt).ToListAsync();
        Assert.Equal(
            [
                ContentEventTypes.PostCreated,
                ContentEventTypes.PostUpdated,
                ContentEventTypes.PostDeleted,
            ],
            events.Select(item => item.EventType).ToArray());
        Assert.Equal([1L, 2L, 3L], events.Select(item => item.AggregateVersion).ToArray());
        foreach (var item in events)
        {
            using var payload = JsonDocument.Parse(item.Payload);
            Assert.False(payload.RootElement.TryGetProperty("body", out _));
            Assert.Equal(post.Id, payload.RootElement.GetProperty("postId").GetGuid());
        }
    }

    [Fact]
    public async Task AudienceFriendshipBlockAndAuthorListsUseLiveAuthoritativeState()
    {
        var (_, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();
        foreach (var account in new[] { alice, bob, carol }) factory.Accounts.AddActiveAccount(account);
        using var aliceClient = factory.ClientFor(alice);
        using var bobClient = factory.ClientFor(bob);

        var publicPost = await ReadPostAsync(await CreatePostAsync(aliceClient, "Public", "public", null, "pub"));
        var friendsPost = await ReadPostAsync(await CreatePostAsync(aliceClient, "Friends", "friends", null, "fri"));
        var privatePost = await ReadPostAsync(await CreatePostAsync(aliceClient, "Private", "private", null, "pri"));

        Assert.Equal(HttpStatusCode.OK, (await bobClient.GetAsync($"/api/v1/content/posts/{publicPost.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bobClient.GetAsync($"/api/v1/content/posts/{friendsPost.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bobClient.GetAsync($"/api/v1/content/posts/{privatePost.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await aliceClient.GetAsync($"/api/v1/content/posts/{privatePost.Id}")).StatusCode);

        factory.Graph.AddFriendship(alice, bob);
        Assert.Equal(HttpStatusCode.OK, (await bobClient.GetAsync($"/api/v1/content/posts/{friendsPost.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bobClient.GetAsync($"/api/v1/content/posts/{privatePost.Id}")).StatusCode);

        var bobView = await ReadPageAsync(await bobClient.GetAsync($"/api/v1/content/authors/{alice}/posts"));
        Assert.Equal([friendsPost.Id, publicPost.Id], bobView.Items.Select(item => item.Id).ToArray());

        var aliceView = await ReadPageAsync(await aliceClient.GetAsync($"/api/v1/content/authors/{alice}/posts"));
        Assert.Equal([privatePost.Id, friendsPost.Id, publicPost.Id], aliceView.Items.Select(item => item.Id).ToArray());

        // A block in either direction hides every audience, even public.
        factory.Graph.AddBlock(bob, alice);
        Assert.Equal(HttpStatusCode.NotFound, (await bobClient.GetAsync($"/api/v1/content/posts/{publicPost.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bobClient.GetAsync($"/api/v1/content/posts/{friendsPost.Id}")).StatusCode);
        Assert.Empty((await ReadPageAsync(await bobClient.GetAsync($"/api/v1/content/authors/{alice}/posts"))).Items);

        factory.Graph.RemoveBlock(bob, alice);
        factory.Graph.RemoveFriendship(alice, bob);
        factory.Graph.AddBlock(alice, bob);
        Assert.Equal(HttpStatusCode.NotFound, (await bobClient.GetAsync($"/api/v1/content/posts/{publicPost.Id}")).StatusCode);

        factory.Graph.RemoveBlock(alice, bob);
        factory.Accounts.SetAccount(alice, "Suspended", 2, eligible: false);
        Assert.Equal(HttpStatusCode.NotFound, (await bobClient.GetAsync($"/api/v1/content/posts/{publicPost.Id}")).StatusCode);
        Assert.Empty((await ReadPageAsync(await bobClient.GetAsync($"/api/v1/content/authors/{alice}/posts"))).Items);

        factory.Accounts.SetAccount(alice, "Active", 2, eligible: true);
        factory.Accounts.SetAccount(bob, "DeletionRequested", 2, eligible: false);
        using (var bobDeleted = factory.ClientFor(bob, accountVersion: 2))
        using (var unauthorized = await bobDeleted.GetAsync("/api/v1/content/me/posts"))
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        factory.Accounts.SetAccount(bob, "Active", 1, eligible: true);
        factory.Accounts.Unavailable = true;
        using (var outage = await bobClient.GetAsync("/api/v1/content/me/posts"))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, outage.StatusCode);
        factory.Accounts.Unavailable = false;

        factory.Graph.Unavailable = true;
        using (var graphOutage = await bobClient.GetAsync($"/api/v1/content/posts/{publicPost.Id}"))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, graphOutage.StatusCode);

        await using var database = Context(connection: factory.Connection);
        var remaining = await database.Posts.CountAsync();
        Assert.Equal(3, remaining);
    }

    [Fact]
    public async Task MyPostsPaginationIsCursorBasedAndStable()
    {
        var (_, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        factory.Accounts.AddActiveAccount(alice);
        using var client = factory.ClientFor(alice);
        var createdIds = new List<Guid>();
        for (var index = 0; index < 5; index++)
        {
            var post = await ReadPostAsync(await CreatePostAsync(client, $"Post {index}", "public", null, $"page-{index}"));
            createdIds.Add(post.Id);
        }

        var seen = new List<Guid>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var path = "/api/v1/content/me/posts?limit=2" +
                (cursor is null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor));
            var page = await ReadPageAsync(await client.GetAsync(path));
            seen.AddRange(page.Items.Select(item => item.Id));
            cursor = page.NextCursor;
            pages++;
        } while (cursor is not null && pages < 5);

        Assert.Equal(3, pages);
        Assert.Equal(createdIds.AsEnumerable().Reverse(), seen);
        Assert.Equal(5, seen.Distinct().Count());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/content/me/posts?limit=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/content/me/posts?limit=51")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/content/me/posts?cursor=bad")).StatusCode);
    }

    [Fact]
    public async Task InternalAuthorizationReturnsLiveDecisionsAndRejectsUnauthorizedCallers()
    {
        var (_, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();
        foreach (var account in new[] { alice, bob, carol }) factory.Accounts.AddActiveAccount(account);
        using var aliceClient = factory.ClientFor(alice);
        using var service = factory.ServiceClientFor(
            ServiceAuthentication.FeedServiceClientId, ServiceAuthentication.ContentFeedScope);

        var publicPost = await ReadPostAsync(await CreatePostAsync(aliceClient, "Public", "public", null, "i-pub"));
        var friendsPost = await ReadPostAsync(await CreatePostAsync(aliceClient, "Friends", "friends", null, "i-fri"));
        var privatePost = await ReadPostAsync(await CreatePostAsync(aliceClient, "Private", "private", null, "i-pri"));
        var missingId = Guid.NewGuid();
        factory.Graph.AddFriendship(alice, bob);

        using (var response = await service.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = new[] { publicPost.Id, friendsPost.Id, privatePost.Id, missingId, publicPost.Id } }))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
            Assert.Equal(4, items.Count);
            Assert.True(items[0].GetProperty("allowed").GetBoolean());
            Assert.Equal("Public", items[0].GetProperty("post").GetProperty("body").GetString());
            Assert.Equal("public", items[0].GetProperty("post").GetProperty("audience").GetString());
            Assert.True(items[1].GetProperty("allowed").GetBoolean());
            Assert.False(items[2].GetProperty("allowed").GetBoolean());
            Assert.Equal(JsonValueKind.Null, items[2].GetProperty("post").ValueKind);
            Assert.False(items[3].GetProperty("allowed").GetBoolean());
        }

        using (var self = await service.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = alice, postIds = new[] { privatePost.Id } }))
        {
            Assert.Equal(HttpStatusCode.OK, self.StatusCode);
            using var json = JsonDocument.Parse(await self.Content.ReadAsStringAsync());
            Assert.True(json.RootElement.GetProperty("items")[0].GetProperty("allowed").GetBoolean());
        }

        factory.Graph.AddBlock(alice, bob);
        using (var blocked = await service.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = new[] { publicPost.Id, friendsPost.Id } }))
        {
            Assert.Equal(HttpStatusCode.OK, blocked.StatusCode);
            using var json = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync());
            Assert.All(json.RootElement.GetProperty("items").EnumerateArray(),
                item => Assert.False(item.GetProperty("allowed").GetBoolean()));
        }

        factory.Graph.RemoveBlock(alice, bob);
        factory.Accounts.SetAccount(alice, "Suspended", 2, eligible: false);
        using (var authorInactive = await service.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = new[] { publicPost.Id, friendsPost.Id } }))
        {
            Assert.Equal(HttpStatusCode.OK, authorInactive.StatusCode);
            using var json = JsonDocument.Parse(await authorInactive.Content.ReadAsStringAsync());
            Assert.All(json.RootElement.GetProperty("items").EnumerateArray(),
                item => Assert.False(item.GetProperty("allowed").GetBoolean()));
        }

        factory.Accounts.SetAccount(alice, "Active", 2, eligible: true);
        factory.Accounts.Unavailable = true;
        using (var identityOutage = await service.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = new[] { publicPost.Id } }))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, identityOutage.StatusCode);
        factory.Accounts.Unavailable = false;
        factory.Graph.Unavailable = true;
        using (var graphOutage = await service.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = new[] { publicPost.Id } }))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, graphOutage.StatusCode);
        factory.Graph.Unavailable = false;

        using (var anonymous = factory.CreateClient())
        using (var response = await anonymous.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = new[] { publicPost.Id } }))
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        using (var user = factory.ClientFor(bob))
        using (var response = await user.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = new[] { publicPost.Id } }))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using (var wrongScope = factory.ServiceClientFor(
            ServiceAuthentication.FeedServiceClientId, ServiceAuthentication.EligibilityScope))
        using (var response = await wrongScope.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = new[] { publicPost.Id } }))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using (var wrongClient = factory.ServiceClientFor(
            ServiceAuthentication.ContentServiceClientId, ServiceAuthentication.ContentFeedScope))
        using (var response = await wrongClient.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = new[] { publicPost.Id } }))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using (var messaging = factory.ServiceClientFor(
            ServiceAuthentication.MessagingServiceClientId, ServiceAuthentication.ContentFeedScope))
        using (var response = await messaging.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = new[] { publicPost.Id } }))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        foreach (var invalid in new object[]
                 {
                     new { viewerId = Guid.Empty, postIds = new[] { publicPost.Id } },
                     new { viewerId = bob, postIds = new[] { Guid.Empty } },
                     new { viewerId = bob },
                 })
        {
            using var response = await service.PostAsJsonAsync(
                "/internal/v1/content/posts/authorize", invalid);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var empty = await service.PostAsJsonAsync(
            "/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = Array.Empty<Guid>() }))
        {
            Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
            using var json = JsonDocument.Parse(await empty.Content.ReadAsStringAsync());
            Assert.Equal(0, json.RootElement.GetProperty("items").GetArrayLength());
        }

        using (var tooMany = await service.PostAsJsonAsync("/internal/v1/content/posts/authorize",
            new { viewerId = bob, postIds = Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToArray() }))
            Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
    }

    [Fact]
    public async Task MigrationsMatchModel()
    {
        var connection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using var database = Context(connection);
        await database.Database.MigrateAsync();
        Assert.False(database.Database.HasPendingModelChanges());
        Assert.NotEmpty(await database.Database.GetAppliedMigrationsAsync());
    }

    private async Task<(string Connection, ContentApiFactory Factory)> CreateHostAsync()
    {
        var connection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var database = Context(connection)) await database.Database.MigrateAsync();
        return (connection, new ContentApiFactory(connection));
    }

    private static ContentDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<ContentDbContext>().UseNpgsql(Pg.Test(connection)).Options);

    private static async Task<HttpResponseMessage> CreatePostAsync(
        HttpClient client, string body, string audience, string? title, string? idempotencyKey,
        object[]? attachments = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/content/posts");
        if (idempotencyKey is not null) request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        request.Content = JsonContent.Create(new { title, body, audience, attachments });
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> UpdatePostAsync(
        HttpClient client, Guid postId, string body, string audience, string ifMatch, string? title = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/content/posts/{postId}");
        request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        request.Content = JsonContent.Create(new { title, body, audience });
        return await client.SendAsync(request);
    }

    private static async Task<PostResponse> ReadPostAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PostResponse>())!;
    }

    private static async Task<PostPageResponse> ReadPageAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PostPageResponse>())!;
    }
}
