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

        var other = Revision(".other { color: #000; }");
        Assert.Throws<ArtifactRejectedException>(() => ArtifactVerifier.Verify(other, html, headers, metadata));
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

    private static (string Html, Dictionary<string, string> Headers, JsonElement Metadata) Artifact(ProfileRevision revision)
    {
        const string html = "<!doctype html><html><body></body></html>";
        var headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "text/html; charset=utf-8",
            ["Content-Security-Policy"] = "default-src 'none'; script-src 'sha256-x'; connect-src 'none'; frame-ancestors https://app.example; sandbox allow-scripts",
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
            ["runtimeDigest"] = new string('a', 64),
            ["htmlDigest"] = CanonicalJson.Sha256Hex(html),
            ["headersDigest"] = CanonicalJson.Sha256Hex(CanonicalJson.StringObject(headers)),
        });
        return (html, headers, metadata);
    }
}
