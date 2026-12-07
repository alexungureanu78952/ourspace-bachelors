using OurSpace.Profiles.Domain;
using Xunit;

namespace OurSpace.Profiles.UnitTests;

public sealed class GenerationRunTests
{
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(120);
    private static readonly DateTimeOffset T0 = new(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStepReport Report = new("scripted", "test-model", "prompt-v1", 1000, 500, 1200, "[]");
    private static readonly Profile Owner = Profile.Create(Guid.NewGuid(), Guid.NewGuid(), "Alex", string.Empty, T0);

    [Fact]
    public void RejectedBuildLeadsToRepairWithFeedbackThenSuccess()
    {
        var run = NewRun();
        var first = run.Claim(Guid.NewGuid(), "w", T0, Lease);
        Assert.Equal("generate", first.Kind);
        var (revision, build) = Candidate(null);
        run.RecordCandidate(1, Report, revision, build, T0);
        Assert.Equal(GenerationRunStatus.Building, run.Status);
        Assert.Null(run.LeaseExpiresAt);

        Reject(build, """[{"code":"CSS_POLICY","severity":"error","message":"Unsupported CSS construct","path":"styles.css"}]""");
        run.OnBuildFinished(build, T0);
        Assert.Equal(GenerationRunStatus.Queued, run.Status);
        Assert.Contains("CSS_POLICY", run.Feedback, StringComparison.Ordinal);
        Assert.True(run.NextCallIsRepair);

        var repair = run.Claim(Guid.NewGuid(), "w", T0, Lease);
        Assert.Equal("repair", repair.Kind);
        var (fixedRevision, fixedBuild) = Candidate(revision);
        run.RecordCandidate(2, Report, fixedRevision, fixedBuild, T0);
        Succeed(fixedBuild);
        run.OnBuildFinished(fixedBuild, T0);

        Assert.Equal(GenerationRunStatus.Succeeded, run.Status);
        Assert.Equal(fixedBuild.ArtifactId, run.ResultArtifactId);
        Assert.Equal(3000, run.TokensUsed);
        Assert.Equal(["rejected", "succeeded"], run.Steps.Select(s => s.BuildOutcome));
    }

    [Fact]
    public void ModelCallBudgetEndsInExhaustedWithLastProblemsVisible()
    {
        var run = NewRun(maxModelCalls: 2);
        run.Claim(Guid.NewGuid(), "w", T0, Lease);
        run.RecordInvalidOutput(1, Report with { Diagnostics = """[{"code":"OUTPUT_FORMAT"}]""" }, T0);
        Assert.Equal(GenerationRunStatus.Queued, run.Status);
        run.Claim(Guid.NewGuid(), "w", T0, Lease);
        run.RecordInvalidOutput(2, Report with { Diagnostics = """[{"code":"OUTPUT_FORMAT_AGAIN"}]""" }, T0);
        Assert.Equal(GenerationRunStatus.Exhausted, run.Status);
        Assert.Contains("OUTPUT_FORMAT_AGAIN", run.Diagnostics, StringComparison.Ordinal);
        Assert.False(run.IsClaimable(T0));
    }

    [Fact]
    public void TokenBudgetStopsRepairs()
    {
        var run = NewRun(maxTokens: 1000);
        run.Claim(Guid.NewGuid(), "w", T0, Lease);
        run.RecordInvalidOutput(1, Report, T0);
        Assert.Equal(GenerationRunStatus.Exhausted, run.Status);
    }

    [Fact]
    public void TransientProviderErrorsRetryWithoutSpendingRepairsButAreBounded()
    {
        var run = NewRun(maxModelCalls: 1);
        for (var i = 1; i <= GenerationRun.MaxProviderRetries; i++)
        {
            run.Claim(Guid.NewGuid(), "w", T0, Lease);
            run.RecordProviderError(i, Report with { InputTokens = 0, OutputTokens = 0 }, transient: true, T0);
            Assert.Equal(GenerationRunStatus.Queued, run.Status);
            Assert.Equal(0, run.ModelCalls);
        }

        run.Claim(Guid.NewGuid(), "w", T0, Lease);
        run.RecordProviderError(GenerationRun.MaxProviderRetries + 1, Report, transient: true, T0);
        Assert.Equal(GenerationRunStatus.Failed, run.Status);
    }

    [Fact]
    public void PermanentProviderErrorFailsImmediately()
    {
        var run = NewRun();
        run.Claim(Guid.NewGuid(), "w", T0, Lease);
        run.RecordProviderError(1, Report with { Diagnostics = """[{"code":"PROVIDER_AUTH"}]""" }, transient: false, T0);
        Assert.Equal(GenerationRunStatus.Failed, run.Status);
        Assert.Contains("PROVIDER_AUTH", run.Diagnostics, StringComparison.Ordinal);
    }

    [Fact]
    public void StaleWorkerCannotReportAndLeaseExpiryCountsTheCall()
    {
        var run = NewRun(maxModelCalls: 2);
        run.Claim(Guid.NewGuid(), "w1", T0, Lease);
        var later = T0 + Lease;
        Assert.True(run.IsClaimable(later));
        run.Claim(Guid.NewGuid(), "w2", later, Lease);
        Assert.Equal(2, run.ModelCalls);
        Assert.Equal("abandoned", run.Steps[0].Outcome);
        Assert.Throws<StaleLeaseException>(() => run.RecordInvalidOutput(1, Report, later));

        var expired = later + Lease;
        Assert.False(run.IsClaimable(expired));
        Assert.True(run.ResolveExpiredLease(expired));
        Assert.Equal(GenerationRunStatus.Exhausted, run.Status);
    }

    [Fact]
    public void CancellationWinsInEveryPhase()
    {
        var queued = NewRun();
        queued.RequestCancellation(T0);
        Assert.Equal(GenerationRunStatus.Cancelled, queued.Status);

        var generating = NewRun();
        generating.Claim(Guid.NewGuid(), "w", T0, Lease);
        generating.RequestCancellation(T0);
        var (revision, build) = Candidate(null);
        generating.RecordCandidate(1, Report, revision, build, T0);
        Assert.Equal(GenerationRunStatus.Cancelled, generating.Status);
        Assert.Equal(BuildJobStatus.Cancelled, build.Status);

        var building = NewRun();
        building.Claim(Guid.NewGuid(), "w", T0, Lease);
        var (revision2, build2) = Candidate(null);
        building.RecordCandidate(1, Report, revision2, build2, T0);
        building.RequestCancellation(T0);
        Succeed(build2);
        building.OnBuildFinished(build2, T0);
        Assert.Equal(GenerationRunStatus.Cancelled, building.Status);
        Assert.Null(building.ResultArtifactId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\u0001prompt")]
    public void InvalidPromptsAreRejected(string prompt) =>
        Assert.Throws<GenerationRejectedException>(() => GenerationRun.Start(Guid.NewGuid(), Owner, Owner.OwnerId, prompt, null, T0));

    [Fact]
    public void GenerationModeAndTemplateAreValidatedAtStart()
    {
        Assert.Throws<GenerationRejectedException>(() => GenerationRun.Start(
            Guid.NewGuid(), Owner, Owner.OwnerId, "A calm profile", null, T0, mode: "unknown"));
        Assert.Throws<GenerationRejectedException>(() => GenerationRun.Start(
            Guid.NewGuid(), Owner, Owner.OwnerId, "A calm profile", null, T0, mode: "theme"));
        Assert.Throws<GenerationRejectedException>(() => GenerationRun.Start(
            Guid.NewGuid(), Owner, Owner.OwnerId, "A calm profile", null, T0, mode: "repair"));
        Assert.Throws<GenerationRejectedException>(() => GenerationRun.Start(
            Guid.NewGuid(), Owner, Owner.OwnerId, "A calm profile", null, T0,
            mode: "theme", templateId: "-invalid-"));

        var run = GenerationRun.Start(
            Guid.NewGuid(), Owner, Owner.OwnerId, "A calm profile", null, T0,
            mode: "theme", templateId: "sidebar");
        Assert.Equal("theme", run.Mode);
        Assert.Equal("sidebar", run.TemplateId);
    }

    [Fact]
    public void UnrelatedBuildJobsAreIgnored()
    {
        var run = NewRun();
        run.Claim(Guid.NewGuid(), "w", T0, Lease);
        var (revision, build) = Candidate(null);
        run.RecordCandidate(1, Report, revision, build, T0);
        var (_, other) = Candidate(null);
        Succeed(other);
        run.OnBuildFinished(other, T0);
        Assert.Equal(GenerationRunStatus.Building, run.Status);
    }

    private static GenerationRun NewRun(int maxModelCalls = 3, int maxTokens = 60_000) =>
        GenerationRun.Start(Guid.NewGuid(), Owner, Owner.OwnerId, "A dark neon profile", null, T0, maxModelCalls, maxTokens);

    private static (ProfileRevision Revision, BuildJob Build) Candidate(ProfileRevision? parent)
    {
        var source = SourceBundle.Create(SourceBundle.SchemaVersionV1, SourceBundle.RuntimeVersionV1, SourceBundle.PolicyVersionV1,
            SourceBundle.EntryPointV1, "export default function Profile({ data }) { return <main />; }", "." + Guid.NewGuid().ToString("N") + " { color: #fff; }");
        var revision = ProfileRevision.Create(Guid.NewGuid(), Owner, parent, parent is null ? RevisionOrigin.Ai : RevisionOrigin.Repair, Owner.OwnerId, T0, source);
        return (revision, BuildJob.Schedule(Guid.NewGuid(), revision, Owner.OwnerId, "{}", T0));
    }

    private static void Reject(BuildJob build, string diagnostics)
    {
        build.Claim(Guid.NewGuid(), "b", T0, Lease);
        build.Complete(build.FencingToken, BuildOutcome.Rejected, false, diagnostics, null, T0);
    }

    private static void Succeed(BuildJob build)
    {
        build.Claim(Guid.NewGuid(), "b", T0, Lease);
        build.Complete(build.FencingToken, BuildOutcome.Succeeded, false, "[]", Guid.NewGuid(), T0);
    }
}
