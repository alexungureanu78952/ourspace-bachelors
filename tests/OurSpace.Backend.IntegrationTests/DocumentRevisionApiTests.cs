using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;
using OurSpace.Profiles.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class DocumentRevisionApiTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Document = """
        {"schemaVersion":"profile-document-v1","theme":{"palette":{"background":"#101322","surface":"#1c2138","text":"#f2f4ff","mutedText":"#b6bdd6","accent":"#5ad1a5","accentText":"#062216","border":"#38405e"},"background":{"kind":"solid"},"typography":{"headingFont":"serif-modern","bodyFont":"system-sans","scale":"normal","headingWeight":700,"headingCase":"normal","letterSpacing":"normal"},"shape":{"radius":12,"borderWidth":1,"borderStyle":"solid"},"spacing":"normal","shadow":"soft","hover":"lift"},"layout":{"kind":"single","regions":{"main":[{"type":"header","id":"header","showTagline":true,"showMood":false,"avatar":"none"},{"type":"about","id":"about","heading":"Hello"}]},"socialSlots":[]}}
        """;

    [Fact]
    public async Task DocumentRevisionIsStoredAndBuildsUseV2Content()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var client = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(client);
        using var content = await PutContentAsync(client, profileId);
        Assert.Equal(HttpStatusCode.OK, content.StatusCode);

        using var created = await client.PostAsJsonAsync($"/api/v1/profiles/{profileId}/revisions", Body(null, "document"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var revision = await created.Content.ReadFromJsonAsync<RevisionResponse>();
        Assert.NotNull(revision);
        Assert.Equal("profile-source-v2", revision.Source.Manifest.SchemaVersion);
        Assert.Equal("document", revision.Source.Manifest.Authoring);
        Assert.Equal(Document.Trim(), revision.Source.Files["profile.json"]);

        using var jobResponse = await client.PostAsync($"/api/v1/profiles/{profileId}/revisions/{revision.Id}/build-jobs", null);
        Assert.Equal(HttpStatusCode.Accepted, jobResponse.StatusCode);
        var job = await jobResponse.Content.ReadFromJsonAsync<BuildJobResponse>();
        Assert.NotNull(job);

        await using var database = Database();
        var snapshot = await database.BuildJobs.Where(j => j.Id == job.Id).Select(j => j.DataSnapshot).SingleAsync();
        using var json = JsonDocument.Parse(snapshot);
        Assert.Equal("profile-data-v2", json.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Equal("A quiet corner", json.RootElement.GetProperty("tagline").GetString());
        Assert.Equal("about-me", json.RootElement.GetProperty("sections")[0].GetProperty("id").GetString());
        Assert.Equal("https://xn--mnich-kva.example/notes",
            json.RootElement.GetProperty("links")[0].GetProperty("url").GetString());
    }

    [Fact]
    public async Task CodeV2RevisionIsAcceptedAndDocumentBundlesRejectExtraFiles()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var client = await OwnerClientAsync(factory);
        var profileId = await CreateProfileAsync(client);

        using var code = await client.PostAsJsonAsync($"/api/v1/profiles/{profileId}/revisions", new
        {
            parentRevisionId = (Guid?)null,
            source = new
            {
                manifest = new
                {
                    schemaVersion = "profile-source-v2",
                    runtimeVersion = "profile-runtime-v2",
                    policyVersion = "profile-policy-v2",
                    entryPoint = "Profile.tsx",
                    authoring = "code",
                },
                files = new Dictionary<string, string>
                {
                    ["Profile.tsx"] = "export default function Profile({ data }) { return <main><h1>{data.displayName}</h1></main>; }",
                    ["styles.css"] = ".x { color: #ffffff; }",
                },
            },
        });
        Assert.Equal(HttpStatusCode.Created, code.StatusCode);

        var mixed = new
        {
            parentRevisionId = (Guid?)null,
            source = new
            {
                manifest = new
                {
                    schemaVersion = "profile-source-v2",
                    runtimeVersion = "profile-runtime-v2",
                    policyVersion = "profile-policy-v2",
                    entryPoint = "profile.json",
                    authoring = "document",
                },
                files = new Dictionary<string, string>
                {
                    ["profile.json"] = Document.Trim(),
                    ["styles.css"] = ".x { color: #ffffff; }",
                },
            },
        };
        using var rejected = await client.PostAsJsonAsync($"/api/v1/profiles/{profileId}/revisions", mixed);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
    }

    private ProfilesDbContext Database() =>
        new(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(postgres.ProfilesConnection).Options);

    private static object Body(Guid? parent, string authoring) => new
    {
        parentRevisionId = parent,
        source = new
        {
            manifest = new
            {
                schemaVersion = "profile-source-v2",
                runtimeVersion = "profile-runtime-v2",
                policyVersion = "profile-policy-v2",
                entryPoint = "profile.json",
                authoring,
            },
            files = new Dictionary<string, string> { ["profile.json"] = Document.Trim() },
        },
    };

    private static async Task<HttpResponseMessage> PutContentAsync(HttpClient client, Guid profileId)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/profiles/{profileId}/content")
        {
            Content = JsonContent.Create(new ProfileContent(
                "profile-data-v2", "Alex", "A quiet corner", "Curious", "My corner of OurSpace.",
                [new ProfileContentSection("about-me", "About me", "A flexible profile.")], [], [],
                [new ProfileContentLink("blog", "Blog", "https://MÜNICH.example/notes")])),
        };
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        return await client.SendAsync(request);
    }

    private static Task<HttpClient> OwnerClientAsync(ProfileApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
        return Task.FromResult(client);
    }

    private static async Task<Guid> CreateProfileAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/profiles/", new { displayName = "Document owner" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProfileResponse>())!.Id;
    }
}
