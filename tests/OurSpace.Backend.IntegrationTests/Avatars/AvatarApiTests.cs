using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;
using OurSpace.Profiles.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class AvatarApiTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task OwnerUploadsAnImageAndPollsTheJob()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var owner = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(owner);

        using var upload = new ByteArrayContent(new byte[] { 1, 2, 3, 4 });
        upload.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        using var response = await owner.PostAsync($"/api/v1/profiles/{profileId}/avatar", upload);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var job = await response.Content.ReadFromJsonAsync<JsonElement>();
        var jobId = job.GetProperty("jobId").GetGuid();
        Assert.Equal("queued", job.GetProperty("status").GetString());

        var status = await owner.GetFromJsonAsync<JsonElement>(
            $"/api/v1/profiles/{profileId}/avatar-jobs/{jobId}");
        Assert.Equal("queued", status.GetProperty("status").GetString());

        using var stranger = await OwnerClientAsync(factory);
        using var hidden = await stranger.GetAsync($"/api/v1/profiles/{profileId}/avatar-jobs/{jobId}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task AssetsAreServedFromThePublicAssetEndpoint()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var owner = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(owner);
        var profile = await owner.GetFromJsonAsync<ProfileResponse>($"/api/v1/profiles/{profileId}");
        var now = DateTimeOffset.UtcNow;
        var job = AvatarJob.Create(Guid.NewGuid(), profileId, profile!.OwnerId, [1], now);
        var bytes = new byte[]
        {
            (byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0,
            (byte)'W', (byte)'E', (byte)'B', (byte)'P',
        };
        var asset = ProfileAsset.Create(Guid.NewGuid(), job, bytes, new string('a', 64), 1, 1, now);

        await using (var database = Database())
        {
            database.ProfileAssets.Add(asset);
            await database.SaveChangesAsync();
        }

        using var anonymous = factory.CreateClient();
        using var response = await anonymous.GetAsync($"/assets/{asset.Id:N}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("public, max-age=31536000, immutable", response.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task GarbageCollectionRemovesOldUnreferencedAssets()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var owner = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(owner);
        var profile = await owner.GetFromJsonAsync<ProfileResponse>($"/api/v1/profiles/{profileId}");
        var old = DateTimeOffset.UtcNow.AddDays(-2);
        var job = AvatarJob.Create(Guid.NewGuid(), profileId, profile!.OwnerId, [1], old);
        var bytes = new byte[]
        {
            (byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0,
            (byte)'W', (byte)'E', (byte)'B', (byte)'P',
        };
        var asset = ProfileAsset.Create(Guid.NewGuid(), job, bytes, new string('a', 64), 1, 1, old);

        await using (var database = Database())
        {
            database.ProfileAssets.Add(asset);
            await database.SaveChangesAsync();
        }

        using var admin = await AdminClientAsync(factory);
        using var collected = await admin.PostAsync("/api/v1/assets/garbage-collection", null);
        Assert.Equal(HttpStatusCode.OK, collected.StatusCode);
        var result = await collected.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(result.GetProperty("deleted").GetInt32() >= 1);

        using var anonymous = factory.CreateClient();
        using var assetResponse = await anonymous.GetAsync($"/assets/{asset.Id}");
        Assert.Equal(HttpStatusCode.NotFound, assetResponse.StatusCode);
    }

    private static Task<HttpClient> AdminClientAsync(ProfileApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add("X-Test-Role", "admin");
        return Task.FromResult(client);
    }

    private ProfilesDbContext Database() =>
        new(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(postgres.ProfilesConnection).Options);

    private static Task<HttpClient> OwnerClientAsync(ProfileApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
        return Task.FromResult(client);
    }

    private static async Task<Guid> CreateProfileAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/profiles/", new { displayName = "Avatar owner" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProfileResponse>())!.Id;
    }
}
