using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

[Collection(BuildDatabaseGroup.Name)]
public sealed class BuildApiTests(PostgresFixture postgres)
{
    private const string Tsx = "export default function Profile({ data }) {\n  return <main className=\"profile\"><h1>{data.displayName}</h1></main>;\n}\n";
    private const string Css = ".profile { color: #111; }";

    [Fact]
    public async Task WorkerBuildsArtifactAndOwnerPreviewsItWithoutSession()
    {
        await using var factory = await FreshFactoryAsync();
        using var owner = User(factory);
        var (profileId, revision) = await CreateRevisionAsync(owner);

        using var scheduled = await owner.PostAsync($"/api/v1/profiles/{profileId}/revisions/{revision.Id}/build-jobs", null);
        Assert.Equal(HttpStatusCode.Accepted, scheduled.StatusCode);
        var job = await scheduled.Content.ReadFromJsonAsync<BuildJobResponse>();
        Assert.Equal("queued", job!.Status);
        using var notBuilt = await owner.GetAsync($"/api/v1/profiles/{profileId}/page");
        Assert.Equal(HttpStatusCode.NotFound, notBuilt.StatusCode);

        using var worker = Worker(factory);
        var claim = await ClaimAsync(worker);
        Assert.Equal(job.Id, claim.GetProperty("jobId").GetGuid());
        Assert.Equal(Tsx, claim.GetProperty("source").GetProperty("files").GetProperty("Profile.tsx").GetString());
        Assert.Equal("Builder", claim.GetProperty("data").GetProperty("displayName").GetString());
        var fencing = claim.GetProperty("fencingToken").GetInt64();

        using var heartbeat = await worker.PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/heartbeat", new { fencingToken = fencing });
        Assert.Equal(HttpStatusCode.OK, heartbeat.StatusCode);

        var completion = new { fencingToken = fencing, outcome = "succeeded", transient = false, diagnostics = Array.Empty<object>(), artifact = Artifact(revision.SourceDigest) };
        using var completed = await worker.PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/completion", completion);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        // A retried identical submission is idempotent.
        using var retried = await worker.PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/completion", completion);
        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);

        var finished = await owner.GetFromJsonAsync<BuildJobResponse>($"/api/v1/build-jobs/{job.Id}");
        Assert.Equal("succeeded", finished!.Status);
        Assert.NotNull(finished.ArtifactId);

        using var current = await owner.GetAsync($"/api/v1/profiles/{profileId}/page");
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        var page = await current.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(finished.ArtifactId, page.GetProperty("artifactId").GetGuid());
        Assert.Equal(revision.Id, page.GetProperty("revisionId").GetGuid());
        Assert.Equal("content.example.test", new Uri(page.GetProperty("url").GetString()!).Host);

        using var session = await owner.PostAsync($"/api/v1/artifacts/{finished.ArtifactId}/preview-sessions", null);
        Assert.Equal(HttpStatusCode.Created, session.StatusCode);
        var url = new Uri((await session.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString()!);
        Assert.Equal("content.example.test", url.Host);

        using var anonymous = factory.CreateClient();
        using var preview = await anonymous.GetAsync(url.AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Equal(ArtifactHtml, await preview.Content.ReadAsStringAsync());
        Assert.EndsWith("sandbox allow-scripts", preview.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        using var guessed = await anonymous.GetAsync("/preview/" + new string('A', 43));
        Assert.Equal(HttpStatusCode.NotFound, guessed.StatusCode);

        using var stranger = User(factory);
        using var foreignPage = await stranger.GetAsync($"/api/v1/profiles/{profileId}/page");
        Assert.Equal(HttpStatusCode.NotFound, foreignPage.StatusCode);
        using var foreignPreview = await stranger.PostAsync($"/api/v1/artifacts/{finished.ArtifactId}/preview-sessions", null);
        Assert.Equal(HttpStatusCode.NotFound, foreignPreview.StatusCode);
        using var foreignJob = await stranger.GetAsync($"/api/v1/build-jobs/{job.Id}");
        Assert.Equal(HttpStatusCode.NotFound, foreignJob.StatusCode);
    }

    [Fact]
    public async Task UsersAndWorkersCannotUseEachOthersEndpoints()
    {
        await using var factory = await FreshFactoryAsync();
        using var owner = User(factory);
        using var claimAsUser = await owner.PostAsJsonAsync("/internal/v1/build-jobs/claim", new { workerId = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, claimAsUser.StatusCode);

        using var worker = Worker(factory);
        using var profilesAsWorker = await worker.GetAsync("/api/v1/profiles/me");
        Assert.Equal(HttpStatusCode.Forbidden, profilesAsWorker.StatusCode);

        using var wrongScope = factory.CreateClient();
        wrongScope.DefaultRequestHeaders.Add("X-Test-Client", "ourspace-worker");
        wrongScope.DefaultRequestHeaders.Add("X-Test-Scope", "ourspace.profiles");
        using var denied = await wrongScope.PostAsJsonAsync("/internal/v1/build-jobs/claim", new { workerId = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task ConcurrentClaimsNeverShareAJobAndStaleWorkersAreFenced()
    {
        await using var factory = await FreshFactoryAsync();
        using var owner = User(factory);
        var (profileId, revision) = await CreateRevisionAsync(owner);
        using var scheduled = await owner.PostAsync($"/api/v1/profiles/{profileId}/revisions/{revision.Id}/build-jobs", null);
        var job = (await scheduled.Content.ReadFromJsonAsync<BuildJobResponse>())!;

        var workers = Enumerable.Range(0, 6).Select(_ => Worker(factory)).ToList();
        var responses = await Task.WhenAll(workers.Select((w, i) => w.PostAsJsonAsync("/internal/v1/build-jobs/claim", new { workerId = "w" + i })));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.NoContent }));
        var claim = await responses.Single(r => r.StatusCode == HttpStatusCode.OK).Content.ReadFromJsonAsync<JsonElement>();
        var fencing = claim.GetProperty("fencingToken").GetInt64();

        using var stale = await workers[0].PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/completion",
            new { fencingToken = fencing + 1, outcome = "rejected", transient = false, diagnostics = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        using var badArtifact = await workers[0].PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/completion",
            new { fencingToken = fencing, outcome = "succeeded", transient = false, diagnostics = Array.Empty<object>(), artifact = Artifact(new string('0', 64)) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badArtifact.StatusCode);

        // The model-free build worker is trusted, but its artifact may never widen the executable policy,
        // smuggle extra markup, or disagree with the runtime digest it reports.
        using var unsafeInline = await workers[0].PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/completion",
            new { fencingToken = fencing, outcome = "succeeded", transient = false, diagnostics = Array.Empty<object>(), artifact = Artifact(revision.SourceDigest, scriptSource: "'unsafe-inline'") });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unsafeInline.StatusCode);
        using var mismatchedHash = await workers[0].PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/completion",
            new { fencingToken = fencing, outcome = "succeeded", transient = false, diagnostics = Array.Empty<object>(), artifact = Artifact(revision.SourceDigest, scriptSource: "'sha256-AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA='") });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, mismatchedHash.StatusCode);
        using var extraMarkup = await workers[0].PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/completion",
            new { fencingToken = fencing, outcome = "succeeded", transient = false, diagnostics = Array.Empty<object>(), artifact = Artifact(revision.SourceDigest, html: ArtifactHtml.Replace("<body>", "<body><script>alert(1)</script>", StringComparison.Ordinal)) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, extraMarkup.StatusCode);
        using var wrongRuntime = await workers[0].PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/completion",
            new { fencingToken = fencing, outcome = "succeeded", transient = false, diagnostics = Array.Empty<object>(), artifact = Artifact(revision.SourceDigest, runtimeDigest: new string('b', 64)) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrongRuntime.StatusCode);

        var diagnostics = new[] { new { code = "JSX_UNSUPPORTED", severity = "error", message = "Calls are not supported.", path = "Profile.tsx:2:10", recommendation = "Remove the call." } };
        using var rejected = await workers[0].PostAsJsonAsync($"/internal/v1/build-jobs/{job.Id}/completion",
            new { fencingToken = fencing, outcome = "rejected", transient = false, diagnostics });
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var final = await owner.GetFromJsonAsync<BuildJobResponse>($"/api/v1/build-jobs/{job.Id}");
        Assert.Equal("rejected", final!.Status);
        Assert.Equal("JSX_UNSUPPORTED", Assert.Single(final.Diagnostics).Code);

        foreach (var response in responses) response.Dispose();
        foreach (var client in workers) client.Dispose();
    }

    [Fact]
    public async Task CancellingQueuedJobPreventsClaim()
    {
        await using var factory = await FreshFactoryAsync();
        using var owner = User(factory);
        var (profileId, revision) = await CreateRevisionAsync(owner);
        using var scheduled = await owner.PostAsync($"/api/v1/profiles/{profileId}/revisions/{revision.Id}/build-jobs", null);
        var job = (await scheduled.Content.ReadFromJsonAsync<BuildJobResponse>())!;

        using var cancelled = await owner.PostAsync($"/api/v1/build-jobs/{job.Id}/cancellation", null);
        Assert.Equal("cancelled", (await cancelled.Content.ReadFromJsonAsync<BuildJobResponse>())!.Status);
        using var again = await owner.PostAsync($"/api/v1/build-jobs/{job.Id}/cancellation", null);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);

        using var worker = Worker(factory);
        using var claim = await worker.PostAsJsonAsync("/internal/v1/build-jobs/claim", new { workerId = "w" });
        Assert.Equal(HttpStatusCode.NoContent, claim.StatusCode);
    }

    // Each test uses its own database so claim ordering is not affected by other tests' queued jobs.
    private async Task<ProfileApiFactory> FreshFactoryAsync()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using (var database = new OurSpace.Profiles.Infrastructure.ProfilesDbContext(
            new DbContextOptionsBuilder<OurSpace.Profiles.Infrastructure.ProfilesDbContext>().UseNpgsql(connection).Options))
        {
            await database.Database.MigrateAsync();
        }

        return new ProfileApiFactory(connection);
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

    private static async Task<JsonElement> ClaimAsync(HttpClient worker)
    {
        using var response = await worker.PostAsJsonAsync("/internal/v1/build-jobs/claim", new { workerId = "test-worker" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<(Guid ProfileId, RevisionResponse Revision)> CreateRevisionAsync(HttpClient owner)
    {
        using var profile = await owner.PostAsJsonAsync("/api/v1/profiles/", new { displayName = "Builder" });
        var profileId = (await profile.Content.ReadFromJsonAsync<ProfileResponse>())!.Id;
        using var created = await owner.PostAsJsonAsync($"/api/v1/profiles/{profileId}/revisions", new
        {
            source = new
            {
                manifest = new { schemaVersion = "profile-source-v1", runtimeVersion = "profile-runtime-v1", policyVersion = "profile-policy-v1", entryPoint = "Profile.tsx" },
                files = new Dictionary<string, string> { ["Profile.tsx"] = Tsx, ["styles.css"] = Css },
            },
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (profileId, (await created.Content.ReadFromJsonAsync<RevisionResponse>())!);
    }

    internal const string ArtifactCss = "body{color:#111}";
    internal const string ArtifactRuntime = "console.log('runtime')";
    internal const string ArtifactPayload = "{\"tree\":{},\"data\":{}}";
    internal const string ArtifactHtml =
        "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">" +
        "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
        "<title>OurSpace profile</title><style>" + ArtifactCss + "</style></head><body>" +
        "<div id=\"root\"></div><script id=\"profile-data\" type=\"application/json\">" +
        ArtifactPayload + "</script><script>" + ArtifactRuntime + "</script></body></html>";

    internal static object Artifact(
        string sourceDigest,
        string? html = null,
        string? scriptSource = null,
        string? runtimeDigest = null)
    {
        var document = html ?? ArtifactHtml;
        var headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "text/html; charset=utf-8",
            ["Content-Security-Policy"] =
                "default-src 'none'; script-src " + (scriptSource ?? "'sha256-" + CspHash(ArtifactRuntime) + "'") +
                "; style-src 'sha256-" + CspHash(ArtifactCss) + "'; connect-src 'none'; img-src 'none'; " +
                "font-src 'none'; base-uri 'none'; form-action 'none'; " +
                "frame-ancestors https://app.example.test; sandbox allow-scripts",
            ["X-Content-Type-Options"] = "nosniff",
            ["Referrer-Policy"] = "no-referrer",
            ["Cache-Control"] = "no-store",
        };
        return new
        {
            html = document,
            headers,
            metadata = new Dictionary<string, string>
            {
                ["artifactFormatVersion"] = "profile-artifact-v1",
                ["sourceSchemaVersion"] = "profile-source-v1",
                ["treeSchemaVersion"] = "profile-tree-v1",
                ["dataSchemaVersion"] = "profile-data-v1",
                ["runtimeVersion"] = "profile-runtime-v1",
                ["policyVersion"] = "profile-policy-v1",
                ["sourceDigest"] = sourceDigest,
                ["runtimeDigest"] = runtimeDigest ?? CanonicalJson.Sha256Hex(ArtifactRuntime),
                ["htmlDigest"] = CanonicalJson.Sha256Hex(document),
                ["headersDigest"] = CanonicalJson.Sha256Hex(CanonicalJson.StringObject(headers)),
            },
        };
    }

    private static string CspHash(string value) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}

[CollectionDefinition(Name)]
public sealed class BuildDatabaseGroup : ICollectionFixture<PostgresFixture>
{
    public const string Name = "Build jobs";
}
