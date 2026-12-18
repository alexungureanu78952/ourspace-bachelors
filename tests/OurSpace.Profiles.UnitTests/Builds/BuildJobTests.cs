using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OurSpace.Profiles.Domain;
using Xunit;

namespace OurSpace.Profiles.UnitTests;

public sealed class BuildJobTests
{
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(60);
    private static readonly DateTimeOffset T0 = new(2026, 11, 22, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ClaimIncrementsFencingAndOnlyCurrentHolderCompletes()
    {
        var job = NewJob();
        var first = job.Claim(Guid.NewGuid(), "w1", T0, Lease);
        Assert.Equal(BuildJobStatus.Running, job.Status);
        Assert.Equal(1, first.FencingToken);

        // Lease expires; a second worker takes over with a higher fencing token.
        var later = T0 + Lease + TimeSpan.FromSeconds(1);
        Assert.True(job.IsClaimable(later));
        var second = job.Claim(Guid.NewGuid(), "w2", later, Lease);
        Assert.Equal(2, second.FencingToken);
        Assert.Equal("abandoned", first.Outcome);

        Assert.Throws<StaleLeaseException>(() => job.Complete(1, BuildOutcome.Rejected, false, "[]", null, later));
        Assert.Throws<StaleLeaseException>(() => job.Heartbeat(1, later, Lease));
        job.Complete(2, BuildOutcome.Succeeded, false, "[]", Guid.NewGuid(), later);
        Assert.Equal(BuildJobStatus.Succeeded, job.Status);
        Assert.NotNull(job.ArtifactId);
        Assert.Null(job.LeaseExpiresAt);
    }

    [Fact]
    public void ExpiredHolderCannotCompleteEvenBeforeReclaim()
    {
        var job = NewJob();
        job.Claim(Guid.NewGuid(), "w1", T0, Lease);
        Assert.Throws<StaleLeaseException>(() => job.Complete(1, BuildOutcome.Rejected, false, "[]", null, T0 + Lease));
    }

    [Fact]
    public void RejectedIsTerminalAndNeverRetried()
    {
        var job = NewJob();
        job.Claim(Guid.NewGuid(), "w1", T0, Lease);
        job.Complete(1, BuildOutcome.Rejected, false, """[{"code":"X"}]""", null, T0);
        Assert.Equal(BuildJobStatus.Rejected, job.Status);
        Assert.Contains("\"X\"", job.Diagnostics, StringComparison.Ordinal);
        Assert.False(job.IsClaimable(T0 + TimeSpan.FromHours(1)));
    }

    [Fact]
    public void TransientFailureRequeuesUntilBudgetIsSpent()
    {
        var job = NewJob(maxAttempts: 2);
        job.Claim(Guid.NewGuid(), "w1", T0, Lease);
        job.Complete(1, BuildOutcome.Failed, true, "[]", null, T0);
        Assert.Equal(BuildJobStatus.Queued, job.Status);
        job.Claim(Guid.NewGuid(), "w1", T0, Lease);
        job.Complete(2, BuildOutcome.Failed, true, "[]", null, T0);
        Assert.Equal(BuildJobStatus.Failed, job.Status);
        Assert.Equal(2, job.Attempts.Count);
    }

    [Fact]
    public void LeaseExpiryWithExhaustedBudgetFails()
    {
        var job = NewJob(maxAttempts: 1);
        job.Claim(Guid.NewGuid(), "w1", T0, Lease);
        var later = T0 + Lease;
        Assert.False(job.IsClaimable(later));
        Assert.True(job.ResolveExpiredLease(later));
        Assert.Equal(BuildJobStatus.Failed, job.Status);
        Assert.Contains("BUILD_LEASE_EXHAUSTED", job.Diagnostics, StringComparison.Ordinal);
    }

    [Fact]
    public void CancellationIsImmediateWhenQueuedAndWinsWhileRunning()
    {
        var queued = NewJob();
        queued.RequestCancellation(T0);
        Assert.Equal(BuildJobStatus.Cancelled, queued.Status);
        queued.RequestCancellation(T0);
        Assert.Equal(BuildJobStatus.Cancelled, queued.Status);

        var running = NewJob();
        running.Claim(Guid.NewGuid(), "w1", T0, Lease);
        running.RequestCancellation(T0);
        Assert.Equal(BuildJobStatus.Running, running.Status);
        running.Complete(1, BuildOutcome.Succeeded, false, "[]", null, T0);
        Assert.Equal(BuildJobStatus.Cancelled, running.Status);
        Assert.Null(running.ArtifactId);

        var expired = NewJob();
        expired.Claim(Guid.NewGuid(), "w1", T0, Lease);
        expired.RequestCancellation(T0);
        Assert.False(expired.IsClaimable(T0 + Lease));
        Assert.True(expired.ResolveExpiredLease(T0 + Lease));
        Assert.Equal(BuildJobStatus.Cancelled, expired.Status);
    }

    [Fact]
    public void TerminalJobsIgnoreCancellation()
    {
        var job = NewJob();
        job.Claim(Guid.NewGuid(), "w1", T0, Lease);
        job.Complete(1, BuildOutcome.Rejected, false, "[]", null, T0);
        job.RequestCancellation(T0);
        Assert.Equal(BuildJobStatus.Rejected, job.Status);
        Assert.False(job.CancellationRequested);
    }

    [Fact]
    public void VerifierBindsArtifactToRevisionAndRuntimePolicy()
    {
        var revision = Revision();
        var (html, headers, metadata) = Artifact(revision);
        var verified = ArtifactVerifier.Verify(revision, html, headers, metadata);
        Assert.Equal(revision.SourceDigest, verified.SourceDigest);

        Assert.Throws<ArtifactRejectedException>(() => ArtifactVerifier.Verify(revision, html + " ", headers, metadata));
        var cookie = new Dictionary<string, string>(headers) { ["Set-Cookie"] = "a=b" };
        Assert.Throws<ArtifactRejectedException>(() => ArtifactVerifier.Verify(revision, html, cookie, metadata));
        var weakCsp = new Dictionary<string, string>(headers) { ["Content-Security-Policy"] = "default-src *" };
        Assert.Throws<ArtifactRejectedException>(() => ArtifactVerifier.Verify(revision, html, weakCsp, metadata));

        var unsafeInline = new Dictionary<string, string>(headers)
        {
            ["Content-Security-Policy"] = headers["Content-Security-Policy"].Replace(
                "'sha256-" + CspHash(Runtime) + "'", "'unsafe-inline'", StringComparison.Ordinal),
        };
        Assert.Throws<ArtifactRejectedException>(() => ArtifactVerifier.Verify(revision, html, unsafeInline, metadata));
        Assert.Throws<ArtifactRejectedException>(() => ArtifactVerifier.Verify(
            revision, html.Replace("<body>", "<body><script>alert(1)</script>", StringComparison.Ordinal), headers, metadata));

        var other = Revision(".other { color: #000; }");
        Assert.Throws<ArtifactRejectedException>(() => ArtifactVerifier.Verify(other, html, headers, metadata));
    }

    [Fact]
    public void PurgingReclaimsHtmlAndKeepsProvenance()
    {
        var revision = Revision();
        var (html, headers, metadata) = Artifact(revision);
        var job = BuildJob.Schedule(
            Guid.NewGuid(), revision, Guid.NewGuid(), """{"schemaVersion":"profile-data-v1"}""", T0);
        job.Claim(Guid.NewGuid(), "w1", T0, Lease);
        var verified = ArtifactVerifier.Verify(revision, html, headers, metadata);
        var artifact = ProfileArtifact.Create(
            Guid.NewGuid(), job, job.Attempts.Single(), revision, verified, T0);

        artifact.Purge(T0);

        Assert.True(artifact.IsPurged);
        Assert.Empty(artifact.Html);
        Assert.Equal(revision.SourceDigest, artifact.SourceDigest);
        Assert.Equal(T0, artifact.PurgedAt);
        artifact.Purge(T0.AddHours(1));
        Assert.Equal(T0, artifact.PurgedAt);

        artifact.Hydrate(verified);
        Assert.False(artifact.IsPurged);
        Assert.Equal(html, artifact.Html);
        Assert.Equal(revision.SourceDigest, artifact.SourceDigest);
    }

    [Fact]
    public void ReplayJobsTargetTheColdArtifactAndKeepTheRecipe()
    {
        var revision = Revision();
        var target = Guid.NewGuid();
        var job = BuildJob.ScheduleReplay(Guid.NewGuid(), revision, Guid.NewGuid(), "{\"schemaVersion\":\"profile-data-v2\"}", T0, 7, target);
        Assert.Equal(target, job.ReplayArtifactId);
        Assert.Equal(revision.Id, job.RevisionId);
        Assert.Equal(7, job.ContentVersion);
        Assert.Null(BuildJob.Schedule(Guid.NewGuid(), revision, Guid.NewGuid(), "{}", T0).ReplayArtifactId);
    }

    private static BuildJob NewJob(int maxAttempts = 3) =>
        BuildJob.Schedule(Guid.NewGuid(), Revision(), Guid.NewGuid(), """{"schemaVersion":"profile-data-v1"}""", T0, maxAttempts);

    private static ProfileRevision Revision(string css = ".p { color: #111; }")
    {
        var profile = Profile.Create(Guid.NewGuid(), Guid.NewGuid(), "Alex", string.Empty, T0);
        var source = SourceBundle.Create(SourceBundle.SchemaVersionV1, SourceBundle.RuntimeVersionV1, SourceBundle.PolicyVersionV1, SourceBundle.EntryPointV1,
            "export default function Profile({ data }) { return <main />; }", css);
        return ProfileRevision.Create(Guid.NewGuid(), profile, null, RevisionOrigin.Manual, profile.OwnerId, T0, source);
    }

    private const string Runtime = "console.log('runtime')";

    private static (string Html, Dictionary<string, string> Headers, JsonElement Metadata) Artifact(ProfileRevision revision)
    {
        const string css = ".p { color: #111; }";
        const string payload = "{\"tree\":{},\"data\":{}}";
        var html =
            "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">" +
            "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
            "<title>OurSpace profile</title><style>" + css + "</style></head><body>" +
            "<div id=\"root\"></div><script id=\"profile-data\" type=\"application/json\">" + payload +
            "</script><script>" + Runtime + "</script></body></html>";
        var headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "text/html; charset=utf-8",
            ["Content-Security-Policy"] =
                "default-src 'none'; script-src 'sha256-" + CspHash(Runtime) +
                "'; style-src 'sha256-" + CspHash(css) + "'; connect-src 'none'; img-src 'none'; " +
                "font-src 'none'; base-uri 'none'; form-action 'none'; " +
                "frame-ancestors https://app.example; sandbox allow-scripts",
            ["X-Content-Type-Options"] = "nosniff",
            ["Referrer-Policy"] = "no-referrer",
            ["Cache-Control"] = "no-store",
        };
        var metadata = JsonSerializer.SerializeToElement(new Dictionary<string, string>
        {
            ["artifactFormatVersion"] = "profile-artifact-v1",
            ["sourceSchemaVersion"] = "profile-source-v1",
            ["treeSchemaVersion"] = "profile-tree-v1",
            ["dataSchemaVersion"] = "profile-data-v1",
            ["runtimeVersion"] = "profile-runtime-v1",
            ["policyVersion"] = "profile-policy-v1",
            ["sourceDigest"] = revision.SourceDigest,
            ["runtimeDigest"] = CanonicalJson.Sha256Hex(Runtime),
            ["htmlDigest"] = CanonicalJson.Sha256Hex(html),
            ["headersDigest"] = CanonicalJson.Sha256Hex(CanonicalJson.StringObject(headers)),
        });
        return (html, headers, metadata);
    }

    private static string CspHash(string value) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
