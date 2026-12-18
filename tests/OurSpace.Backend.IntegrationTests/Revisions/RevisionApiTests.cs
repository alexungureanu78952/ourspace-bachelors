using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class RevisionApiTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Tsx = "export default function Profile({ data }) {\n  return <main className=\"profile\"><h1>{data.displayName}</h1></main>;\n}\n";

    [Fact]
    public async Task OwnerCreatesListsAndReadsRevisions()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var client = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(client);

        using var first = await client.PostAsJsonAsync($"/api/v1/profiles/{profileId}/revisions", Body(null, ".profile { color: #111; }"));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var created = await first.Content.ReadFromJsonAsync<RevisionResponse>();
        Assert.NotNull(created);
        Assert.Equal("manual", created.Origin);
        Assert.Matches("^[0-9a-f]{64}$", created.SourceDigest);

        Guid lastId = created.Id;
        for (var i = 0; i < 2; i++)
        {
            using var next = await client.PostAsJsonAsync($"/api/v1/profiles/{profileId}/revisions", Body(lastId, $".profile {{ color: #22{i}; }}"));
            Assert.Equal(HttpStatusCode.Created, next.StatusCode);
            lastId = (await next.Content.ReadFromJsonAsync<RevisionResponse>())!.Id;
        }

        var page = await client.GetFromJsonAsync<RevisionPage>($"/api/v1/profiles/{profileId}/revisions?limit=2");
        Assert.NotNull(page);
        Assert.Equal(lastId, page.Items[0].Id);
        Assert.Equal(2, page.Items.Count);
        Assert.NotNull(page.NextCursor);
        var rest = await client.GetFromJsonAsync<RevisionPage>($"/api/v1/profiles/{profileId}/revisions?limit=2&cursor={Uri.EscapeDataString(page.NextCursor)}");
        Assert.Equal([created.Id], rest!.Items.Select(r => r.Id));
        Assert.Null(rest.NextCursor);

        var read = await client.GetFromJsonAsync<RevisionResponse>($"/api/v1/profiles/{profileId}/revisions/{created.Id}");
        Assert.Equal(Tsx, read!.Source.Files["Profile.tsx"]);
        Assert.Equal(created.CreatedAt, read.CreatedAt);
        Assert.Equal(created.SourceDigest, read.SourceDigest);
    }

    [Fact]
    public async Task OtherUsersGetNotFound()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var owner = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(owner);
        using var created = await owner.PostAsJsonAsync($"/api/v1/profiles/{profileId}/revisions", Body(null, ".profile { color: #111; }"));
        var revision = await created.Content.ReadFromJsonAsync<RevisionResponse>();

        using var stranger = await OwnerClientAsync(factory);
        using var append = await stranger.PostAsJsonAsync($"/api/v1/profiles/{profileId}/revisions", Body(null, ".x { color: #111; }"));
        Assert.Equal(HttpStatusCode.NotFound, append.StatusCode);
        using var list = await stranger.GetAsync($"/api/v1/profiles/{profileId}/revisions");
        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
        using var read = await stranger.GetAsync($"/api/v1/profiles/{profileId}/revisions/{revision!.Id}");
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
    }

    [Fact]
    public async Task MalformedUnsupportedAndOversizeRequestsAreRejected()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var client = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(client);
        var path = $"/api/v1/profiles/{profileId}/revisions";

        using var unknownFile = await PostRawAsync(client, path, """{"source":{"manifest":{"schemaVersion":"profile-source-v1","runtimeVersion":"profile-runtime-v1","policyVersion":"profile-policy-v1","entryPoint":"Profile.tsx"},"files":{"Profile.tsx":"","styles.css":"","evil.js":"x"}}}""");
        Assert.Equal(HttpStatusCode.BadRequest, unknownFile.StatusCode);
        using var missing = await PostRawAsync(client, path, """{"source":{"manifest":{"schemaVersion":"profile-source-v1"}}}""");
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var notJson = await PostRawAsync(client, path, "{not json");
        Assert.Equal(HttpStatusCode.BadRequest, notJson.StatusCode);

        using var version = await client.PostAsJsonAsync(path, Body(null, ".p { color: #111; }", runtime: "profile-runtime-v9"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, version.StatusCode);
        using var problem = JsonDocument.Parse(await version.Content.ReadAsStringAsync());
        Assert.Equal("SOURCE_UNSUPPORTED_VERSION", problem.RootElement.GetProperty("code").GetString());

        using var foreignParent = await client.PostAsJsonAsync(path, Body(Guid.NewGuid(), ".p { color: #111; }"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, foreignParent.StatusCode);

        using var oversize = await client.PostAsJsonAsync(path, Body(null, new string('a', 140 * 1024)));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversize.StatusCode);

        using var cursor = await client.GetAsync(path + "?cursor=garbage");
        Assert.Equal(HttpStatusCode.BadRequest, cursor.StatusCode);

        await using var database = Database();
        Assert.Equal(0, await database.Revisions.CountAsync(r => r.ProfileId == profileId));
    }

    [Fact]
    public async Task DatabaseRejectsRevisionUpdates()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var client = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(client);
        using var created = await client.PostAsJsonAsync($"/api/v1/profiles/{profileId}/revisions", Body(null, ".p { color: #111; }"));
        var revision = await created.Content.ReadFromJsonAsync<RevisionResponse>();

        await using var connection = new NpgsqlConnection(postgres.ProfilesConnection);
        await connection.OpenAsync();
        await using var update = new NpgsqlCommand("""UPDATE "ProfileRevisions" SET "StylesCss" = '' WHERE "Id" = @id""", connection);
        update.Parameters.AddWithValue("id", revision!.Id);
        var error = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.IntegrityConstraintViolation, error.SqlState);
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
        using var response = await client.PostAsJsonAsync("/api/v1/profiles/", new { displayName = "Revision owner" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProfileResponse>())!.Id;
    }

    private static Task<HttpResponseMessage> PostRawAsync(HttpClient client, string path, string json) =>
        client.PostAsync(path, new StringContent(json, Encoding.UTF8, "application/json"));

    private static object Body(Guid? parent, string css, string runtime = "profile-runtime-v1") => new
    {
        parentRevisionId = parent,
        source = new
        {
            manifest = new { schemaVersion = "profile-source-v1", runtimeVersion = runtime, policyVersion = "profile-policy-v1", entryPoint = "Profile.tsx" },
            files = new Dictionary<string, string> { ["Profile.tsx"] = Tsx, ["styles.css"] = css },
        },
    };
}
