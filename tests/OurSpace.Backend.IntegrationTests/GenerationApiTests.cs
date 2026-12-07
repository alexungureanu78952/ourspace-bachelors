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
public sealed class GenerationApiTests(PostgresFixture postgres)
{
    private const string BadTsx = "export default function Profile({ data }) { return <main onClick={go()}>{data.bio}</main>; }";
    private const string GoodTsx = "export default function Profile({ data }) { return <main className=\"p\"><h1>{data.displayName}</h1></main>; }";

    [Fact]
    public async Task GenerationModesAreValidatedAndCarriedToTheWorkerClaim()
    {
        var (factory, _) = await FreshFactoryAsync();
        await using var _factory = factory;
        using var owner = User(factory);
        using var worker = Worker(factory);
        var profileId = await CreateProfileAsync(owner);

        using var unknown = await owner.PostAsJsonAsync(
            $"/api/v1/profiles/{profileId}/generation-runs", new { prompt = "A calm profile", mode = "unknown" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.StatusCode);
        using var themeWithoutTemplate = await owner.PostAsJsonAsync(
            $"/api/v1/profiles/{profileId}/generation-runs", new { prompt = "A calm profile", mode = "theme" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, themeWithoutTemplate.StatusCode);
        using var repairWithoutBase = await owner.PostAsJsonAsync(
            $"/api/v1/profiles/{profileId}/generation-runs", new { prompt = "A calm profile", mode = "repair" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repairWithoutBase.StatusCode);

        using var started = await owner.PostAsJsonAsync(
            $"/api/v1/profiles/{profileId}/generation-runs",
            new { prompt = "A calm profile", mode = "theme", templateId = "sidebar" });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var run = (await started.Content.ReadFromJsonAsync<GenerationRunResponse>())!;
        Assert.Equal("theme", run.Mode);
        Assert.Equal("sidebar", run.TemplateId);

        var claim = await ClaimGenerationAsync(worker);
        Assert.Equal("theme", claim.GetProperty("mode").GetString());
        Assert.Equal("sidebar", claim.GetProperty("templateId").GetString());
    }

    [Fact]
    public async Task RankedRunsStoreAndExposeAllAlternatives()
    {
        var (factory, _) = await FreshFactoryAsync();
        await using var _factory = factory;
        using var owner = User(factory);
        using var worker = Worker(factory);
        var profileId = await CreateProfileAsync(owner);

        using var started = await owner.PostAsJsonAsync(
            $"/api/v1/profiles/{profileId}/generation-runs",
            new { prompt = "Three ideas", mode = "ranked" });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var run = (await started.Content.ReadFromJsonAsync<GenerationRunResponse>())!;
        var claim = await ClaimGenerationAsync(worker);

        const string first = "{\"schemaVersion\":\"profile-document-v1\"}";
        const string second = "{\"schemaVersion\":\"profile-document-v1\",\"variant\":2}";
        using var reported = await worker.PostAsJsonAsync(
            $"/internal/v1/generation-runs/{run.Id}/steps",
            new
            {
                fencingToken = claim.GetProperty("fencingToken").GetInt64(),
                outcome = "candidate",
                transient = false,
                provider = "scripted",
                model = "test-model",
                promptVersion = "profile-ranked-plans-v1",
                inputTokens = 100,
                outputTokens = 50,
                latencyMs = 10,
                diagnostics = Array.Empty<object>(),
                authoring = "document",
                files = new Dictionary<string, string> { ["profile.json"] = first },
                alternatives = new[] { first, second },
            });
        Assert.Equal(HttpStatusCode.OK, reported.StatusCode);

        var stored = await GetRunAsync(owner, run.Id);
        Assert.Equal(new[] { first, second }, stored.Alternatives);
    }

    [Fact]
    public async Task RejectedCandidateIsRepairedFromFeedbackUntilItBuilds()
    {
        var (factory, connection) = await FreshFactoryAsync();
        await using var _ = factory;
        using var owner = User(factory);
        var profileId = await CreateProfileAsync(owner);
        using var worker = Worker(factory);

        using var started = await owner.PostAsJsonAsync($"/api/v1/profiles/{profileId}/generation-runs", new { prompt = "A calm green profile" });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var run = (await started.Content.ReadFromJsonAsync<GenerationRunResponse>())!;
        using var second = await owner.PostAsJsonAsync($"/api/v1/profiles/{profileId}/generation-runs", new { prompt = "Another" });
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);

        // Step 1: the model answers with a layout the validator will reject.
        var claim = await ClaimGenerationAsync(worker);
        Assert.Equal("generate", claim.GetProperty("kind").GetString());
        Assert.Equal("A calm green profile", claim.GetProperty("prompt").GetString());
        Assert.Equal(JsonValueKind.Null, claim.GetProperty("previousSource").ValueKind);
        await ReportAsync(worker, run.Id, claim, "candidate", BadTsx);
        Assert.Equal("building", (await GetRunAsync(owner, run.Id)).Status);

        var build = await ClaimBuildAsync(worker);
        using var rejected = await worker.PostAsJsonAsync($"/internal/v1/build-jobs/{build.GetProperty("jobId").GetGuid()}/completion", new
        {
            fencingToken = build.GetProperty("fencingToken").GetInt64(),
            outcome = "rejected",
            transient = false,
            diagnostics = new[] { new { code = "JSX_EXPRESSION", severity = "error", message = "Calls are not supported.", path = "Profile.tsx:1:55", recommendation = "Remove the call." } },
        });
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var afterReject = await GetRunAsync(owner, run.Id);
        Assert.Equal("queued", afterReject.Status);
        Assert.Equal("JSX_EXPRESSION", Assert.Single(afterReject.Diagnostics).Code);

        // Step 2: the repair sees the previous source and the validator's findings.
        var repair = await ClaimGenerationAsync(worker);
        Assert.Equal("repair", repair.GetProperty("kind").GetString());
        Assert.Equal(BadTsx, repair.GetProperty("previousSource").GetProperty("files").GetProperty("Profile.tsx").GetString());
        Assert.Equal("JSX_EXPRESSION", repair.GetProperty("feedback")[0].GetProperty("code").GetString());
        await ReportAsync(worker, run.Id, repair, "candidate", GoodTsx);

        var repairBuild = await ClaimBuildAsync(worker);
        var repairJobId = repairBuild.GetProperty("jobId").GetGuid();
        using var succeeded = await worker.PostAsJsonAsync($"/internal/v1/build-jobs/{repairJobId}/completion", new
        {
            fencingToken = repairBuild.GetProperty("fencingToken").GetInt64(),
            outcome = "succeeded",
            transient = false,
            diagnostics = Array.Empty<object>(),
            artifact = BuildApiTests.Artifact(CanonicalDigest(GoodTsx)),
        });
        Assert.Equal(HttpStatusCode.OK, succeeded.StatusCode);

        var final = await GetRunAsync(owner, run.Id);
        Assert.Equal("succeeded", final.Status);
        Assert.NotNull(final.ResultArtifactId);
        Assert.Equal(2, final.ModelCalls);
        Assert.Equal(["generate", "repair"], final.Steps.Select(s => s.Kind));
        Assert.Equal(["rejected", "succeeded"], final.Steps.Select(s => s.BuildOutcome));

        // Provenance: the repair is a child of the rejected AI revision.
        await using var database = new ProfilesDbContext(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(connection).Options);
        var revisions = await database.Revisions.Where(r => r.ProfileId == profileId).OrderBy(r => r.Sequence).ToListAsync();
        Assert.Equal([RevisionOrigin.Ai, RevisionOrigin.Repair], revisions.Select(r => r.Origin));
        Assert.Equal(revisions[0].Id, revisions[1].ParentRevisionId);

        using var stranger = User(factory);
        using var hidden = await stranger.GetAsync($"/api/v1/generation-runs/{run.Id}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task DocumentCandidateCarriesTheContentCatalogAndCreatesAV2Revision()
    {
        var (factory, connection) = await FreshFactoryAsync();
        await using var _ = factory;
        using var owner = User(factory);
        var profileId = await CreateProfileAsync(owner);
        using var worker = Worker(factory);

        var update = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/profiles/{profileId}/content")
        {
            Content = JsonContent.Create(new ProfileContent(
                "profile-data-v2", "Alex", "", "", "Hi",
                [new ProfileContentSection("about-me", "About me", "Text")],
                [new ProfileContentList("music", "Music", ["Jazz"])],
                [])),
        };
        update.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        using var updated = await owner.SendAsync(update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        using var started = await owner.PostAsJsonAsync($"/api/v1/profiles/{profileId}/generation-runs", new { prompt = "A calm profile" });
        var run = (await started.Content.ReadFromJsonAsync<GenerationRunResponse>())!;
        var claim = await ClaimGenerationAsync(worker);
        Assert.Contains(claim.GetProperty("content").EnumerateArray(), item =>
            item.GetProperty("type").GetString() == "list" && item.GetProperty("id").GetString() == "music");

        var document = """{"schemaVersion":"profile-document-v1"}""";
        using var reported = await worker.PostAsJsonAsync($"/internal/v1/generation-runs/{run.Id}/steps", new
        {
            fencingToken = claim.GetProperty("fencingToken").GetInt64(),
            outcome = "candidate",
            transient = false,
            provider = "scripted",
            model = "test-model",
            promptVersion = "profile-prompt-v3",
            inputTokens = 10,
            outputTokens = 20,
            latencyMs = 5,
            diagnostics = Array.Empty<object>(),
            authoring = "document",
            files = new Dictionary<string, string> { ["profile.json"] = document },
        });
        Assert.Equal(HttpStatusCode.OK, reported.StatusCode);

        var build = await ClaimBuildAsync(worker);
        Assert.Equal("profile-source-v2", build.GetProperty("source").GetProperty("manifest").GetProperty("schemaVersion").GetString());
        Assert.Equal(document, build.GetProperty("source").GetProperty("files").GetProperty("profile.json").GetString());
        Assert.Equal("profile-data-v2", build.GetProperty("data").GetProperty("schemaVersion").GetString());
        Assert.Equal("music", build.GetProperty("data").GetProperty("lists")[0].GetProperty("id").GetString());

        using var rejected = await worker.PostAsJsonAsync($"/internal/v1/build-jobs/{build.GetProperty("jobId").GetGuid()}/completion", new
        {
            fencingToken = build.GetProperty("fencingToken").GetInt64(),
            outcome = "rejected",
            transient = false,
            diagnostics = new[] { new { code = "DOCUMENT_INVALID", severity = "error", message = "Bad theme.", path = "/theme", recommendation = "Fix it." } },
        });
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);

        var repair = await ClaimGenerationAsync(worker);
        Assert.Equal("repair", repair.GetProperty("kind").GetString());
        Assert.Equal(document, repair.GetProperty("previousSource").GetProperty("files").GetProperty("profile.json").GetString());

        await using var database = new ProfilesDbContext(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(connection).Options);
        var revision = await database.Revisions.SingleAsync(r => r.ProfileId == profileId);
        Assert.Equal("document", revision.Authoring);
        Assert.Equal(document, revision.DocumentJson);
    }

    [Fact]
    public async Task UnusableOutputAndRepeatedReportsAreHandled()
    {
        var (factory, _) = await FreshFactoryAsync();
        await using var disposeFactory = factory;
        using var owner = User(factory);
        var profileId = await CreateProfileAsync(owner);
        using var worker = Worker(factory);
        using var started = await owner.PostAsJsonAsync($"/api/v1/profiles/{profileId}/generation-runs", new { prompt = "Anything" });
        var run = (await started.Content.ReadFromJsonAsync<GenerationRunResponse>())!;

        var claim = await ClaimGenerationAsync(worker);
        var invalid = Report(claim, "invalid_output", null);
        using var first = await worker.PostAsJsonAsync($"/internal/v1/generation-runs/{run.Id}/steps", invalid);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var repeated = await worker.PostAsJsonAsync($"/internal/v1/generation-runs/{run.Id}/steps", invalid);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        var afterInvalid = await GetRunAsync(owner, run.Id);
        Assert.Equal("queued", afterInvalid.Status);
        Assert.Equal(1, afterInvalid.ModelCalls);

        // An oversized candidate becomes repair feedback instead of a revision.
        var next = await ClaimGenerationAsync(worker);
        await ReportAsync(worker, run.Id, next, "candidate", new string('x', SourceBundle.MaxProfileTsxLength + 1));
        var afterOversize = await GetRunAsync(owner, run.Id);
        Assert.Equal("queued", afterOversize.Status);
        Assert.Equal("SOURCE_FILE_TOO_LARGE", Assert.Single(afterOversize.Diagnostics).Code);

        using var cancelled = await owner.PostAsync($"/api/v1/generation-runs/{run.Id}/cancellation", null);
        Assert.Equal("cancelled", (await cancelled.Content.ReadFromJsonAsync<GenerationRunResponse>())!.Status);
        using var none = await worker.PostAsJsonAsync("/internal/v1/generation-runs/claim", new { workerId = "w" });
        Assert.Equal(HttpStatusCode.NoContent, none.StatusCode);

        using var userAsWorker = await owner.PostAsJsonAsync("/internal/v1/generation-runs/claim", new { workerId = "w" });
        Assert.Equal(HttpStatusCode.Forbidden, userAsWorker.StatusCode);
    }

    private static string CanonicalDigest(string tsx) =>
        SourceBundle.Create(SourceBundle.SchemaVersionV1, SourceBundle.RuntimeVersionV1, SourceBundle.PolicyVersionV1, SourceBundle.EntryPointV1, tsx, Css).Digest;

    private const string Css = ".p { color: #2a6; }";

    private static object Report(JsonElement claim, string outcome, string? tsx) => new
    {
        fencingToken = claim.GetProperty("fencingToken").GetInt64(),
        outcome,
        transient = false,
        provider = "scripted",
        model = "test-model",
        promptVersion = "profile-prompt-v1",
        inputTokens = 900,
        outputTokens = 300,
        latencyMs = 50,
        diagnostics = outcome == "invalid_output"
            ? new[] { new { code = "OUTPUT_FORMAT", severity = "error", message = "Reply was not JSON.", path = "", recommendation = "Reply with the JSON object only." } }
            : [],
        files = tsx is null ? null : new Dictionary<string, string> { ["Profile.tsx"] = tsx, ["styles.css"] = Css },
    };

    private static async Task ReportAsync(HttpClient worker, Guid runId, JsonElement claim, string outcome, string? tsx)
    {
        using var response = await worker.PostAsJsonAsync($"/internal/v1/generation-runs/{runId}/steps", Report(claim, outcome, tsx));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<JsonElement> ClaimGenerationAsync(HttpClient worker)
    {
        using var response = await worker.PostAsJsonAsync("/internal/v1/generation-runs/claim", new { workerId = "gen" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> ClaimBuildAsync(HttpClient worker)
    {
        using var response = await worker.PostAsJsonAsync("/internal/v1/build-jobs/claim", new { workerId = "build" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<GenerationRunResponse> GetRunAsync(HttpClient owner, Guid runId) =>
        (await owner.GetFromJsonAsync<GenerationRunResponse>($"/api/v1/generation-runs/{runId}"))!;

    private static async Task<Guid> CreateProfileAsync(HttpClient owner)
    {
        using var profile = await owner.PostAsJsonAsync("/api/v1/profiles/", new { displayName = "Generator" });
        return (await profile.Content.ReadFromJsonAsync<ProfileResponse>())!.Id;
    }

    private async Task<(ProfileApiFactory Factory, string Connection)> FreshFactoryAsync()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using (var database = new ProfilesDbContext(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(connection).Options))
        {
            await database.Database.MigrateAsync();
        }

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
