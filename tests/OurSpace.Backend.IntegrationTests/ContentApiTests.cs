using System.Net;
using System.Net.Http.Json;
using System.Text;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class ContentApiTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task LegacyProfileReadsAsV2AndOwnerCanUpdateContent()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var client = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(client);

        var legacy = await client.GetFromJsonAsync<ProfileContentResponse>($"/api/v1/profiles/{profileId}/content");
        Assert.NotNull(legacy);
        Assert.Equal(1, legacy.Version);
        Assert.Equal("Content owner", legacy.Content.DisplayName);
        Assert.Equal("profile-data-v2", legacy.Content.SchemaVersion);
        Assert.Empty(legacy.Content.Lists);

        using var update = await PutContentAsync(client, profileId, 1, Content());
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<ProfileContentResponse>();
        Assert.Equal(2, updated!.Version);
        Assert.Equal("Alex", updated.Content.DisplayName);

        var read = await client.GetFromJsonAsync<ProfileContentResponse>($"/api/v1/profiles/{profileId}/content");
        Assert.Equal(2, read!.Version);
        Assert.Equal("A quiet corner", read.Content.Tagline);
        Assert.Equal("Jazz", read.Content.Lists[0].Items[1]);
        Assert.Equal("https://xn--mnich-kva.example/notes", read.Content.Links![0].Url);

        var profile = await client.GetFromJsonAsync<ProfileResponse>($"/api/v1/profiles/{profileId}");
        Assert.Equal("Alex", profile!.DisplayName);
        Assert.Equal("My corner of OurSpace.", profile.Bio);
    }

    [Fact]
    public async Task IfMatchIsRequiredAndStaleVersionsFail()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var client = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(client);

        using var missing = await client.PutAsync($"/api/v1/profiles/{profileId}/content",
            new StringContent(ContentJson(), Encoding.UTF8, "application/json"));
        Assert.Equal((HttpStatusCode)428, missing.StatusCode);

        using var first = await PutContentAsync(client, profileId, 1, Content());
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var stale = await PutContentAsync(client, profileId, 1, Content());
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
    }

    [Fact]
    public async Task InvalidAndForeignContentIsRejected()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var owner = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(owner);

        using var unknown = await PutRawAsync(owner, profileId, 1,
            """{"schemaVersion":"profile-data-v2","displayName":"Alex","tagline":"","mood":"","bio":"","sections":[],"lists":[],"facts":[],"token":"secret"}""");
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        using var invalidId = await PutRawAsync(owner, profileId, 1,
            """{"schemaVersion":"profile-data-v2","displayName":"Alex","tagline":"","mood":"","bio":"","sections":[{"id":"About","heading":"About","body":""}],"lists":[],"facts":[]}""");
        Assert.Equal(HttpStatusCode.BadRequest, invalidId.StatusCode);

        using var unsafeLink = await PutRawAsync(owner, profileId, 1,
            """{"schemaVersion":"profile-data-v2","displayName":"Alex","tagline":"","mood":"","bio":"","sections":[],"lists":[],"facts":[],"links":[{"id":"bad","label":"Bad","url":"javascript:alert(1)"}]}""");
        Assert.Equal(HttpStatusCode.BadRequest, unsafeLink.StatusCode);

        using var stranger = await OwnerClientAsync(factory);
        using var foreign = await PutContentAsync(stranger, profileId, 1, Content());
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var read = await stranger.GetAsync($"/api/v1/profiles/{profileId}/content");
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
    }

    private static ProfileContent Content() =>
        new(
            "profile-data-v2",
            "Alex",
            "A quiet corner",
            "Curious",
            "My corner of OurSpace.",
            [new ProfileContentSection("about-me", "About me", "A flexible profile.")],
            [new ProfileContentList("music", "Music", ["Ambient", "Jazz"])],
            [new ProfileContentFacts("basics", "Basics", [new ProfileContentFactItem("Location", "Bucharest")])],
            [new ProfileContentLink("blog", "Blog", "https://MÜNICH.example/notes")]);

    private static string ContentJson() => Content().Serialize();

    private static Task<HttpClient> OwnerClientAsync(ProfileApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
        return Task.FromResult(client);
    }

    private static async Task<Guid> CreateProfileAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/profiles/", new { displayName = "Content owner" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProfileResponse>())!.Id;
    }

    private static Task<HttpResponseMessage> PutContentAsync(HttpClient client, Guid profileId, int version, ProfileContent content) =>
        PutRawAsync(client, profileId, version, content.Serialize());

    private static Task<HttpResponseMessage> PutRawAsync(HttpClient client, Guid profileId, int version, string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/profiles/{profileId}/content")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("If-Match", "\"" + version + "\"");
        return client.SendAsync(request);
    }
}
