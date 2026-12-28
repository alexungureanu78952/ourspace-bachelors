using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OurSpace.Content.Application;
using OurSpace.Content.Domain;
using OurSpace.Content.Infrastructure;
using OurSpace.Hosting;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class ContentMediaTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task MediaUploadWorkerCompletionAttachmentDeliveryAndDeletionFlowWorks()
    {
        var (connection, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        factory.Accounts.AddActiveAccount(alice);
        factory.Accounts.AddActiveAccount(bob);
        using var aliceClient = factory.ClientFor(alice);
        using var bobClient = factory.ClientFor(bob);
        using var worker = factory.ServiceClientFor(ServiceAuthentication.WorkerClientId, ServiceAuthentication.ContentWorkerScope);

        var uploadBytes = new byte[] { 137, 80, 78, 71, 1, 2, 3 };
        using (var upload = await UploadAsync(aliceClient, "image/png", uploadBytes))
        {
            Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
            using var json = JsonDocument.Parse(await upload.Content.ReadAsStringAsync());
            var mediaId = json.RootElement.GetProperty("mediaId").GetGuid();
            Assert.Equal("image", json.RootElement.GetProperty("kind").GetString());
            Assert.Equal("queued", json.RootElement.GetProperty("status").GetString());

            using (var status = await aliceClient.GetAsync($"/api/v1/content/media/{mediaId}"))
            {
                Assert.Equal(HttpStatusCode.OK, status.StatusCode);
                using var statusJson = JsonDocument.Parse(await status.Content.ReadAsStringAsync());
                Assert.Equal("queued", statusJson.RootElement.GetProperty("status").GetString());
            }

            using (var foreign = await bobClient.GetAsync($"/api/v1/content/media/{mediaId}"))
                Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
            using (var foreignDelete = await bobClient.DeleteAsync($"/api/v1/content/media/{mediaId}"))
                Assert.Equal(HttpStatusCode.NotFound, foreignDelete.StatusCode);

            using (var claimResponse = await worker.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { }))
            {
                Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
                using var claim = JsonDocument.Parse(await claimResponse.Content.ReadAsStringAsync());
                Assert.Equal(mediaId, claim.RootElement.GetProperty("jobId").GetGuid());
                Assert.Equal("image", claim.RootElement.GetProperty("kind").GetString());
                Assert.Equal("image/png", claim.RootElement.GetProperty("declaredContentType").GetString());
                Assert.Equal(Convert.ToBase64String(uploadBytes), claim.RootElement.GetProperty("originalBase64").GetString());
                var fencing = claim.RootElement.GetProperty("fencingToken").GetInt64();
                Assert.True(fencing > 0);
                Assert.Equal(HttpStatusCode.NoContent,
                    (await worker.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { })).StatusCode);

                using (var heartbeat = await worker.PostAsJsonAsync(
                    $"/internal/v1/media-jobs/{mediaId}/heartbeat", new { fencingToken = fencing }))
                    Assert.Equal(HttpStatusCode.OK, heartbeat.StatusCode);

                var fullBytes = new byte[] { 1, 2, 3, 4 };
                var thumbBytes = new byte[] { 5, 6 };
                using (var complete = await worker.PostAsJsonAsync(
                    $"/internal/v1/media-jobs/{mediaId}/completion",
                    new
                    {
                        fencingToken = fencing,
                        succeeded = true,
                        variants = new object[]
                        {
                            new { name = "full", contentType = "image/webp", base64 = Convert.ToBase64String(fullBytes), width = 100, height = 80 },
                            new { name = "thumb", contentType = "image/webp", base64 = Convert.ToBase64String(thumbBytes), width = 25, height = 20 },
                        },
                    }))
                {
                    Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
                    using var completeJson = JsonDocument.Parse(await complete.Content.ReadAsStringAsync());
                    Assert.Equal("ready", completeJson.RootElement.GetProperty("status").GetString());
                }

                using (var repeat = await worker.PostAsJsonAsync(
                    $"/internal/v1/media-jobs/{mediaId}/completion",
                    new { fencingToken = fencing, succeeded = false, reason = "late" }))
                    Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);

                using (var ready = await aliceClient.GetAsync($"/api/v1/content/media/{mediaId}"))
                {
                    Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
                    using var readyJson = JsonDocument.Parse(await ready.Content.ReadAsStringAsync());
                    Assert.Equal("ready", readyJson.RootElement.GetProperty("status").GetString());
                    var variants = readyJson.RootElement.GetProperty("variants").EnumerateArray().ToList();
                    Assert.Equal(2, variants.Count);
                    Assert.Equal("full", variants[0].GetProperty("name").GetString());
                    Assert.Equal("thumb", variants[1].GetProperty("name").GetString());
                }

                var post = await CreatePostWithAttachmentsAsync(
                    aliceClient, "post-media-1", mediaId, "Photo alt");
                Assert.Single(post.Attachments);
                var attachment = post.Attachments[0];
                Assert.Equal(mediaId, attachment.MediaId);
                Assert.Equal("image", attachment.Kind);
                Assert.Equal("Photo alt", attachment.Alt);
                Assert.Equal(100, attachment.Width);
                Assert.Equal(80, attachment.Height);
                Assert.Equal(["full", "thumb"], attachment.Variants.Select(variant => variant.Name).ToArray());

                using (var replay = await CreatePostRawAsync(aliceClient, "post-media-1", mediaId, "Photo alt"))
                {
                    Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
                    Assert.True(replay.Headers.TryGetValues("Idempotency-Replayed", out var values) &&
                        values.Contains("true"));
                }

                using (var duplicateAttachment = await CreatePostRawAsync(aliceClient, "post-media-2", mediaId, null))
                    Assert.Equal(HttpStatusCode.BadRequest, duplicateAttachment.StatusCode);
                using (var deleteAttachedMedia = await aliceClient.DeleteAsync($"/api/v1/content/media/{mediaId}"))
                    Assert.Equal(HttpStatusCode.Conflict, deleteAttachedMedia.StatusCode);

                using var anonymous = factory.CreateClient();
                using (var delivered = await anonymous.GetAsync($"/post-media/{mediaId}/full"))
                {
                    Assert.Equal(HttpStatusCode.OK, delivered.StatusCode);
                    Assert.Equal("image/webp", delivered.Content.Headers.ContentType?.MediaType);
                    Assert.Equal(fullBytes, await delivered.Content.ReadAsByteArrayAsync());
                    Assert.Equal("public, max-age=31536000, immutable", delivered.Headers.CacheControl?.ToString());
                    Assert.Equal("nosniff", delivered.Headers.GetValues("X-Content-Type-Options").Single());
                    Assert.Equal("cross-origin", delivered.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
                    Assert.NotNull(delivered.Headers.ETag);
                }

                using (var missingVariant = await anonymous.GetAsync($"/post-media/{mediaId}/missing"))
                    Assert.Equal(HttpStatusCode.NotFound, missingVariant.StatusCode);

                using (var deleted = await aliceClient.DeleteAsync($"/api/v1/content/posts/{post.Id}"))
                    Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
                using (var afterDelete = await anonymous.GetAsync($"/post-media/{mediaId}/full"))
                    Assert.Equal(HttpStatusCode.NotFound, afterDelete.StatusCode);

                await using (var database = Context(connection))
                {
                    var row = await database.MediaAssets.AsNoTracking().SingleAsync(item => item.Id == mediaId);
                    Assert.NotNull(row.PurgedAt);
                    Assert.Equal(post.Id, row.AttachedPostId);
                }

                // An unattached or purged asset is garbage-collected; an active post's media is retained.
                var activeMedia = await UploadAndCompleteAsync(
                    aliceClient, worker, "image/jpeg", new byte[] { 9, 8, 7 }, "image/webp", 40, 30);
                await CreatePostWithAttachmentsAsync(aliceClient, "active-media", activeMedia, null);
                using var staleMedia = await UploadAsync(aliceClient, "image/png", new byte[] { 1, 1 });
                using var staleIdDoc = JsonDocument.Parse(await staleMedia.Content.ReadAsStringAsync());
                var staleMediaId = staleIdDoc.RootElement.GetProperty("mediaId").GetGuid();
                using var scope = factory.Services.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<IMediaStore>();
                var deletedCount = await store.CollectGarbageAsync(DateTimeOffset.UtcNow.AddDays(2), CancellationToken.None);
                Assert.True(deletedCount >= 2);
                using var stillAvailable = await anonymous.GetAsync($"/post-media/{activeMedia}/full");
                Assert.Equal(HttpStatusCode.OK, stillAvailable.StatusCode);
                using var staleStatus = await aliceClient.GetAsync($"/api/v1/content/media/{staleMediaId}");
                Assert.Equal(HttpStatusCode.NotFound, staleStatus.StatusCode);
            }
        }
    }

    [Fact]
    public async Task MediaValidationWorkerPolicyAndKindLimitsAreEnforced()
    {
        var (_, factory) = await CreateHostAsync();
        await using var host = factory;
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        factory.Accounts.AddActiveAccount(alice);
        factory.Accounts.AddActiveAccount(bob);
        using var aliceClient = factory.ClientFor(alice);
        using var bobClient = factory.ClientFor(bob);
        using var worker = factory.ServiceClientFor(ServiceAuthentication.WorkerClientId, ServiceAuthentication.ContentWorkerScope);

        using (var unsupported = await UploadAsync(aliceClient, "text/plain", [1, 2, 3]))
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, unsupported.StatusCode);
        using (var empty = await UploadAsync(aliceClient, "image/png", []))
            Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        using (var tooLarge = await UploadAsync(aliceClient, "image/png", new byte[5 * 1024 * 1024 + 1]))
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);

        using (var anonymous = factory.CreateClient())
        using (var response = await anonymous.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { }))
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using (var user = factory.ClientFor(alice))
        using (var response = await user.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { }))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var wrongScope = factory.ServiceClientFor(ServiceAuthentication.WorkerClientId, "ourspace.worker"))
        using (var response = await wrongScope.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { }))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var wrongClient = factory.ServiceClientFor("ourspace-feed-service", ServiceAuthentication.ContentWorkerScope))
        using (var response = await wrongClient.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { }))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var noContent = await worker.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { }))
            Assert.Equal(HttpStatusCode.NoContent, noContent.StatusCode);

        // Invalid worker output fails the attempt but retries; the old fencing token is rejected.
        var mediaBytes = new byte[] { 1, 2, 3 };
        using var upload = await UploadAsync(aliceClient, "image/png", mediaBytes);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        Guid mediaId;
        using (var uploaded = JsonDocument.Parse(await upload.Content.ReadAsStringAsync()))
            mediaId = uploaded.RootElement.GetProperty("mediaId").GetGuid();
        using var claimResponse = await worker.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { });
        Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
        long firstFencing;
        using (var claim = JsonDocument.Parse(await claimResponse.Content.ReadAsStringAsync()))
            firstFencing = claim.RootElement.GetProperty("fencingToken").GetInt64();
        using (var invalid = await worker.PostAsJsonAsync(
            $"/internal/v1/media-jobs/{mediaId}/completion",
            new
            {
                fencingToken = firstFencing,
                succeeded = true,
                variants = new object[]
                {
                    new { name = "full", contentType = "image/webp", base64 = Convert.ToBase64String(new byte[] { 1 }), width = 30, height = 20 },
                },
            }))
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using (var stale = await worker.PostAsJsonAsync(
            $"/internal/v1/media-jobs/{mediaId}/heartbeat", new { fencingToken = firstFencing }))
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        using var secondClaimResponse = await worker.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { });
        Assert.Equal(HttpStatusCode.OK, secondClaimResponse.StatusCode);
        long secondFencing;
        using (var secondClaim = JsonDocument.Parse(await secondClaimResponse.Content.ReadAsStringAsync()))
            secondFencing = secondClaim.RootElement.GetProperty("fencingToken").GetInt64();
        Assert.NotEqual(firstFencing, secondFencing);
        using (var completed = await worker.PostAsJsonAsync(
            $"/internal/v1/media-jobs/{mediaId}/completion",
            new
            {
                fencingToken = secondFencing,
                succeeded = false,
                reason = "worker could not decode",
            }))
            Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        // Drain the retried job to its terminal failed state so later uploads are what the worker claims next.
        using (var thirdClaimResponse = await worker.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { }))
        {
            Assert.Equal(HttpStatusCode.OK, thirdClaimResponse.StatusCode);
            using var thirdClaim = JsonDocument.Parse(await thirdClaimResponse.Content.ReadAsStringAsync());
            Assert.Equal(mediaId, thirdClaim.RootElement.GetProperty("jobId").GetGuid());
            var thirdFencing = thirdClaim.RootElement.GetProperty("fencingToken").GetInt64();
            using var terminal = await worker.PostAsJsonAsync(
                $"/internal/v1/media-jobs/{mediaId}/completion",
                new { fencingToken = thirdFencing, succeeded = false, reason = "still undecodable" });
            Assert.Equal(HttpStatusCode.OK, terminal.StatusCode);
            using var terminalJson = JsonDocument.Parse(await terminal.Content.ReadAsStringAsync());
            Assert.Equal("failed", terminalJson.RootElement.GetProperty("status").GetString());
        }

        // Attachment validation: unready, foreign, duplicate and per-kind limits.
        var secondReady = await UploadAndCompleteAsync(aliceClient, worker, "image/png", new byte[] { 4, 5 }, "image/webp", 10, 10);
        using (var foreignPost = await CreatePostRawAsync(bobClient, "foreign-media", secondReady, null))
            Assert.Equal(HttpStatusCode.BadRequest, foreignPost.StatusCode);
        using (var duplicateAttachments = await CreatePostRawWithAttachmentsAsync(
            aliceClient, "duplicate-media", new[] { (secondReady, (string?)null), (secondReady, (string?)null) }))
            Assert.Equal(HttpStatusCode.BadRequest, duplicateAttachments.StatusCode);

        var videoOne = await UploadAndCompleteAsync(
            aliceClient, worker, "video/mp4", new byte[] { 1 }, "video/mp4", 640, 360, 1000, "video", "poster", "image/webp", 512, 288);
        var videoTwo = await UploadAndCompleteAsync(
            aliceClient, worker, "video/mp4", new byte[] { 2 }, "video/mp4", 640, 360, 1000, "video", "poster", "image/webp", 512, 288);
        using (var twoVideos = await CreatePostRawWithAttachmentsAsync(
            aliceClient, "two-videos", new[] { (videoOne, (string?)null), (videoTwo, (string?)null) }))
            Assert.Equal(HttpStatusCode.BadRequest, twoVideos.StatusCode);
    }

    private async Task<(string Connection, ContentApiFactory Factory)> CreateHostAsync()
    {
        var connection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var database = Context(connection)) await database.Database.MigrateAsync();
        return (connection, new ContentApiFactory(connection));
    }

    private static ContentDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<ContentDbContext>().UseNpgsql(Pg.Test(connection)).Options);

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, string contentType, byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        return client.PostAsync("/api/v1/content/media", content);
    }

    private static async Task<Guid> UploadAndCompleteAsync(
        HttpClient owner, HttpClient worker, string inputType, byte[] inputBytes, string variantType, int width, int height)
    {
        using var upload = await UploadAsync(owner, inputType, inputBytes);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        Guid mediaId;
        using (var json = JsonDocument.Parse(await upload.Content.ReadAsStringAsync()))
            mediaId = json.RootElement.GetProperty("mediaId").GetGuid();
        using var claimResponse = await worker.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { });
        Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
        long fencing;
        using (var claim = JsonDocument.Parse(await claimResponse.Content.ReadAsStringAsync()))
            fencing = claim.RootElement.GetProperty("fencingToken").GetInt64();
        using var completion = await worker.PostAsJsonAsync(
            $"/internal/v1/media-jobs/{mediaId}/completion",
            new
            {
                fencingToken = fencing,
                succeeded = true,
                variants = new object[]
                {
                    new { name = "full", contentType = variantType, base64 = Convert.ToBase64String(new byte[] { 1 }), width, height },
                    new { name = "thumb", contentType = variantType, base64 = Convert.ToBase64String(new byte[] { 2 }), width = Math.Min(width, 64), height = Math.Min(height, 64) },
                },
            });
        Assert.Equal(HttpStatusCode.OK, completion.StatusCode);
        return mediaId;
    }

    private static async Task<Guid> UploadAndCompleteAsync(
        HttpClient owner, HttpClient worker, string inputType, byte[] inputBytes, string variantType, int width, int height,
        int durationMs, string primaryName, string posterName, string posterType, int posterWidth, int posterHeight)
    {
        using var upload = await UploadAsync(owner, inputType, inputBytes);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        Guid mediaId;
        using (var json = JsonDocument.Parse(await upload.Content.ReadAsStringAsync()))
            mediaId = json.RootElement.GetProperty("mediaId").GetGuid();
        using var claimResponse = await worker.PostAsJsonAsync("/internal/v1/media-jobs/claim", new { });
        Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
        long fencing;
        using (var claim = JsonDocument.Parse(await claimResponse.Content.ReadAsStringAsync()))
            fencing = claim.RootElement.GetProperty("fencingToken").GetInt64();
        using var completion = await worker.PostAsJsonAsync(
            $"/internal/v1/media-jobs/{mediaId}/completion",
            new
            {
                fencingToken = fencing,
                succeeded = true,
                variants = new object[]
                {
                    new { name = primaryName, contentType = variantType, base64 = Convert.ToBase64String(new byte[] { 1 }), width, height, durationMs },
                    new { name = posterName, contentType = posterType, base64 = Convert.ToBase64String(new byte[] { 2 }), width = posterWidth, height = posterHeight },
                },
            });
        Assert.Equal(HttpStatusCode.OK, completion.StatusCode);
        return mediaId;
    }

    private static async Task<PostResponse> CreatePostWithAttachmentsAsync(
        HttpClient client, string key, Guid mediaId, string? alt)
    {
        using var response = await CreatePostRawAsync(client, key, mediaId, alt);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PostResponse>())!;
    }

    private static async Task<HttpResponseMessage> CreatePostRawAsync(
        HttpClient client, string key, Guid mediaId, string? alt)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/content/posts");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        request.Content = JsonContent.Create(new
        {
            body = "Post with media",
            audience = "public",
            attachments = new[] { new { mediaId, alt } },
        });
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> CreatePostRawWithAttachmentsAsync(
        HttpClient client, string key, IReadOnlyList<(Guid MediaId, string? Alt)> attachments)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/content/posts");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        request.Content = JsonContent.Create(new
        {
            body = "Post with media",
            audience = "public",
            attachments = attachments.Select(item => new { mediaId = item.MediaId, alt = item.Alt }).ToArray(),
        });
        return await client.SendAsync(request);
    }
}
