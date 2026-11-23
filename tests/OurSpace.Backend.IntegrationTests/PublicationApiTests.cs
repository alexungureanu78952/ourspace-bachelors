using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;
using OurSpace.Profiles.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

[Collection(BuildDatabaseGroup.Name)]
public sealed class PublicationApiTests(PostgresFixture postgres)
{
    private const string Tsx = "export default function Profile({ data }) { return <main><h1>{data.displayName}</h1></main>; }";
    private const string Css = ".p { color: #111; }";

    [Fact]
    public async Task OwnerPublishesUnpublishesAndSeesAuditHistory()
    {
        var (factory, connection) = await FreshFactoryAsync();
        await using var _ = factory;
        using var owner = User(factory);
        using var worker = Worker(factory);
        var (profileId, artifactId) = await BuildArtifactAsync(owner, worker);

        var initial = await owner.GetFromJsonAsync<PublicationResponse>($"/api/v1/profiles/{profileId}/publication");
        Assert.NotNull(initial);
        Assert.Null(initial.ArtifactId);
        Assert.Equal(1, initial.Version);

        using var published = await PutAsync(owner, profileId, 1, artifactId);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var afterPublish = await published.Content.ReadFromJsonAsync<PublicationResponse>();
        Assert.Equal(artifactId, afterPublish!.ArtifactId);
        Assert.Equal(2, afterPublish.Version);

        using var stale = await PutAsync(owner, profileId, 1, artifactId);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        using var unpublished = await PutAsync(owner, profileId, 2, null);
        Assert.Equal(HttpStatusCode.OK, unpublished.StatusCode);
        var afterUnpublish = await unpublished.Content.ReadFromJsonAsync<PublicationResponse>();
        Assert.Null(afterUnpublish!.ArtifactId);
        Assert.Equal(3, afterUnpublish.Version);

        var history = await owner.GetFromJsonAsync<List<PublicationAuditResponse>>(
            $"/api/v1/profiles/{profileId}/publication/history");
        Assert.NotNull(history);
        Assert.Equal(["unpublish", "publish"], history.Select(item => item.Action));
        Assert.All(history, item => Assert.Equal(profileId, item.ProfileId));

        await using var database = Database(connection);
        Assert.Equal(2, await database.PublicationAudits.CountAsync(item => item.ProfileId == profileId));
    }

    [Fact]
    public async Task ValidationRequiresConsentAndRejectsStaleContent()
    {
        var (factory, connection) = await FreshFactoryAsync();
        await using var _ = factory;
        using var owner = User(factory);
        using var worker = Worker(factory);
        var (profileId, artifactId) = await BuildArtifactAsync(owner, worker);

        var report = await owner.GetFromJsonAsync<PublicationValidationResponse>(
            $"/api/v1/profiles/{profileId}/publication/validation?artifactId={artifactId}");
        Assert.NotNull(report);
        Assert.Empty(report.Errors);
        Assert.NotEmpty(report.Warnings);
        Assert.Equal(report.ContentVersion, report.CurrentContentVersion);

        using var noConsent = await PutAsync(owner, profileId, 1, artifactId, acceptModeration: false);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noConsent.StatusCode);
        var noConsentBody = await noConsent.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PUBLICATION_MODERATION_CONSENT_REQUIRED", noConsentBody.GetProperty("code").GetString());

        using var noWarnings = await PutAsync(owner, profileId, 1, artifactId, acceptWarnings: false);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noWarnings.StatusCode);
        var noWarningsBody = await noWarnings.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PUBLICATION_WARNINGS_NOT_ACCEPTED", noWarningsBody.GetProperty("code").GetString());

        using var contentRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/profiles/{profileId}/content")
        {
            Content = JsonContent.Create(new ProfileContent(
                "profile-data-v2", "Publisher", "", "", "A new bio.", [], [], [])),
        };
        contentRequest.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        using var contentUpdated = await owner.SendAsync(contentRequest);
        Assert.Equal(HttpStatusCode.OK, contentUpdated.StatusCode);

        var stale = await owner.GetFromJsonAsync<PublicationValidationResponse>(
            $"/api/v1/profiles/{profileId}/publication/validation?artifactId={artifactId}");
        Assert.Contains(stale!.Errors, item => item.Code == "CONTENT_STALE");

        using var stalePublish = await PutAsync(owner, profileId, 1, artifactId);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, stalePublish.StatusCode);

        await using var database = Database(connection);
        Assert.Empty(await database.PublicationValidations.Where(item => item.ProfileId == profileId).ToListAsync());
        Assert.Empty(await database.PublicationAudits.Where(item => item.ProfileId == profileId).ToListAsync());
    }

    [Fact]
    public async Task ForeignArtifactAndMissingIfMatchAreRefused()
    {
        var (factory, connection) = await FreshFactoryAsync();
        await using var _ = factory;
        using var owner = User(factory);
        using var worker = Worker(factory);
        var (profileId, _) = await BuildArtifactAsync(owner, worker);
        using var otherOwner = User(factory);
        var (_, foreignArtifactId) = await BuildArtifactAsync(otherOwner, worker);

        using var noMatch = await owner.PutAsJsonAsync($"/api/v1/profiles/{profileId}/publication",
            new { artifactId = foreignArtifactId });
        Assert.Equal((HttpStatusCode)428, noMatch.StatusCode);

        using var foreign = await PutAsync(owner, profileId, 1, foreignArtifactId);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, foreign.StatusCode);

        using var stranger = User(factory);
        using var hidden = await stranger.GetAsync($"/api/v1/profiles/{profileId}/publication");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using var hiddenHistory = await stranger.GetAsync($"/api/v1/profiles/{profileId}/publication/history");
        Assert.Equal(HttpStatusCode.NotFound, hiddenHistory.StatusCode);

        await using var database = Database(connection);
        Assert.Empty(await database.PublicationAudits.Where(item => item.ProfileId == profileId).ToListAsync());
    }

    private static async Task<(Guid ProfileId, Guid ArtifactId)> BuildArtifactAsync(HttpClient owner, HttpClient worker)
    {
        using var profile = await owner.PostAsJsonAsync("/api/v1/profiles/", new { displayName = "Publisher" });
        var profileId = (await profile.Content.ReadFromJsonAsync<ProfileResponse>())!.Id;
        using var revisionResponse = await owner.PostAsJsonAsync($"/api/v1/profiles/{profileId}/revisions", new
        {
            source = new
            {
                manifest = new
                {
                    schemaVersion = "profile-source-v1",
                    runtimeVersion = "profile-runtime-v1",
                    policyVersion = "profile-policy-v1",
                    entryPoint = "Profile.tsx",
                },
                files = new Dictionary<string, string> { ["Profile.tsx"] = Tsx, ["styles.css"] = Css },
            },
        });
        var revision = (await revisionResponse.Content.ReadFromJsonAsync<RevisionResponse>())!;
        using var scheduled = await owner.PostAsync(
            $"/api/v1/profiles/{profileId}/revisions/{revision.Id}/build-jobs", null);
        var job = (await scheduled.Content.ReadFromJsonAsync<BuildJobResponse>())!;

        using var claimResponse = await worker.PostAsJsonAsync("/internal/v1/build-jobs/claim", new { workerId = "publisher" });
        var claim = await claimResponse.Content.ReadFromJsonAsync<JsonElement>();
        using var completed = await worker.PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/completion", new
        {
            fencingToken = claim.GetProperty("fencingToken").GetInt64(),
            outcome = "succeeded",
            transient = false,
            diagnostics = Array.Empty<object>(),
            artifact = BuildApiTests.Artifact(revision.SourceDigest),
        });
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        var finished = await owner.GetFromJsonAsync<BuildJobResponse>($"/api/v1/build-jobs/{job.Id}");
        return (profileId, finished!.ArtifactId!.Value);
    }

    private static Task<HttpResponseMessage> PutAsync(
        HttpClient client, Guid profileId, int version, Guid? artifactId,
        bool acceptWarnings = true, bool acceptModeration = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/profiles/{profileId}/publication")
        {
            Content = JsonContent.Create(new { artifactId, acceptWarnings, acceptModeration }),
        };
        request.Headers.TryAddWithoutValidation("If-Match", "\"" + version + "\"");
        return client.SendAsync(request);
    }

    private static ProfilesDbContext Database(string connection) =>
        new(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(connection).Options);

    private async Task<(ProfileApiFactory Factory, string Connection)> FreshFactoryAsync()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var database = Database(connection);
        await database.Database.MigrateAsync();
        return (new ProfileApiFactory(connection), connection);
    }

    private static HttpClient User(ProfileApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
        return client;
    }

    private static HttpClient Worker(ProfileApiFactory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Client", "ourspace-worker");
        client.DefaultRequestHeaders.Add("X-Test-Scope", "ourspace.worker");
        return client;
    }
}
