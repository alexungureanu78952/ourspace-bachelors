using System.Text.Json;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record WorkerClaim(
    Guid JobId, Guid AttemptId, int AttemptNumber, long FencingToken, DateTimeOffset LeaseExpiresAt,
    SourceBundleDto Source, JsonElement Data, string AssetOrigin);

public sealed record WorkerLease(DateTimeOffset LeaseExpiresAt, bool CancellationRequested);

public sealed record ArtifactSubmission(string Html, IReadOnlyDictionary<string, string> Headers, JsonElement Metadata);

public sealed record WorkerCompletion(long FencingToken, BuildOutcome Outcome, bool Transient, IReadOnlyList<BuildDiagnostic> Diagnostics, ArtifactSubmission? Artifact);

/// <summary>A malformed worker result (HTTP 400): it never changes job state.</summary>
public sealed class InvalidWorkerResultException(string message) : Exception(message);

/// <summary>
/// Internal claim/heartbeat/completion protocol for build workers. Callers are authorized as workers at the
/// transport boundary; these operations never act on behalf of a user.
/// </summary>
public sealed class WorkerOperations(IRevisionStore revisions, IBuildStore builds, TimeProvider clock)
{
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(60);
    public const int MaxDiagnostics = 50;

    public async Task<WorkerClaim?> ClaimAsync(
        string workerId, string assetOrigin, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(workerId) || workerId.Length > 100 || workerId.Any(char.IsControl))
        {
            throw new InvalidWorkerResultException("workerId must be 1-100 printable characters.");
        }

        var claimed = await builds.ClaimNextAsync(workerId, clock.GetUtcNow(), Lease, cancellationToken);
        if (claimed is null) return null;
        var (job, attempt, revision) = claimed;
        using var data = JsonDocument.Parse(job.DataSnapshot);
        return new WorkerClaim(job.Id, attempt.Id, attempt.AttemptNumber, job.FencingToken, job.LeaseExpiresAt!.Value,
            RevisionOperations.ToSourceDto(revision), data.RootElement.Clone(), assetOrigin);
    }

    public async Task<WorkerLease> HeartbeatAsync(Guid jobId, long fencingToken, CancellationToken cancellationToken)
    {
        var job = await builds.FindJobAsync(jobId, cancellationToken) ?? throw new StaleLeaseException("Unknown job.");
        job.Heartbeat(fencingToken, clock.GetUtcNow(), Lease);
        await SaveOrStaleAsync(job, null, cancellationToken);
        return new WorkerLease(job.LeaseExpiresAt!.Value, job.CancellationRequested);
    }

    /// <summary>Idempotent for the same attempt and outcome; any other result for a stale lease is a conflict.</summary>
    public async Task<BuildJobResponse> CompleteAsync(Guid jobId, WorkerCompletion completion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(completion);
        var diagnostics = NormalizeDiagnostics(completion.Diagnostics);
        if (completion.Outcome == BuildOutcome.Succeeded != (completion.Artifact is not null))
        {
            throw new InvalidWorkerResultException("Exactly the succeeded outcome carries an artifact.");
        }

        if (completion.Outcome != BuildOutcome.Failed && completion.Transient)
        {
            throw new InvalidWorkerResultException("Only failed outcomes can be transient.");
        }

        var job = await builds.FindJobAsync(jobId, cancellationToken) ?? throw new StaleLeaseException("Unknown job.");
        var previous = job.Attempts.SingleOrDefault(a => a.FencingToken == completion.FencingToken);
        if (previous?.Outcome is { } recorded && job.FencingToken == completion.FencingToken)
        {
            // Retried submission of a result we already stored.
            if (string.Equals(recorded, completion.Outcome.ToString(), StringComparison.OrdinalIgnoreCase) || recorded == "cancelled")
            {
                return BuildOperations.ToResponse(job);
            }

            throw new StaleLeaseException("A different result was already recorded for this attempt.");
        }

        var now = clock.GetUtcNow();
        ProfileArtifact? artifact = null;
        Guid? completedArtifactId = null;
        var holdsLease = job.Status == BuildJobStatus.Running && job.FencingToken == completion.FencingToken;
        if (completion.Artifact is { } submitted && holdsLease && !job.CancellationRequested)
        {
            var revision = await revisions.FindAsync(job.ProfileId, job.RevisionId, cancellationToken)
                ?? throw new InvalidOperationException("A job's revision is missing.");
            var verified = ArtifactVerifier.Verify(revision, submitted.Html, submitted.Headers, submitted.Metadata);
            if (job.ReplayArtifactId is { } replayId)
            {
                // A replay materializes a cold historical artifact from its saved recipe; the artifact keeps its
                // identity, moderation review and history entry.
                var target = await builds.FindArtifactAsync(replayId, cancellationToken)
                    ?? throw new ArtifactRejectedException("The artifact to re-render is missing.");
                if (target.ProfileId != job.ProfileId || target.RevisionId != revision.Id ||
                    target.SourceDigest != verified.SourceDigest)
                {
                    throw new ArtifactRejectedException("The re-rendered artifact does not match its saved recipe.");
                }

                if (target.IsPurged)
                {
                    target.Hydrate(verified);
                    artifact = target;
                }

                completedArtifactId = target.Id;
            }
            else
            {
                var attempt = job.Attempts.Single(a => a.FencingToken == job.FencingToken);
                artifact = ProfileArtifact.Create(
                    Guid.NewGuid(), job, attempt, revision, verified, now, AvatarAssetId(job.DataSnapshot));
                completedArtifactId = artifact.Id;
            }
        }

        // Stale leases are rejected here before anything is stored; a cancelled job stores no artifact.
        job.Complete(completion.FencingToken, completion.Outcome, completion.Transient,
            JsonSerializer.Serialize(diagnostics, BuildOperations.Json), completedArtifactId, now);
        await SaveOrStaleAsync(job, job.Status == BuildJobStatus.Succeeded ? artifact : null, cancellationToken);
        return BuildOperations.ToResponse(job);
    }

    private async Task SaveOrStaleAsync(BuildJob job, ProfileArtifact? artifact, CancellationToken cancellationToken)
    {
        try
        {
            await builds.SaveAsync(job, artifact, cancellationToken);
        }
        catch (ConcurrentUpdateException exception)
        {
            throw new StaleLeaseException("The job changed concurrently: " + exception.Message);
        }
    }

    private static Guid? AvatarAssetId(string dataSnapshot)
    {
        try
        {
            using var document = JsonDocument.Parse(dataSnapshot);
            if (document.RootElement.TryGetProperty("avatar", out var avatar) &&
                avatar.ValueKind == JsonValueKind.Object &&
                avatar.TryGetProperty("assetId", out var assetId) &&
                Guid.TryParse(assetId.GetString(), out var parsed))
            {
                return parsed;
            }
        }
        catch (JsonException)
        {
            // The build validator will reject a malformed snapshot before this point.
        }

        return null;
    }

    internal static List<BuildDiagnostic> NormalizeDiagnostics(IReadOnlyList<BuildDiagnostic>? diagnostics)
    {
        diagnostics ??= [];
        if (diagnostics.Count > MaxDiagnostics) throw new InvalidWorkerResultException($"At most {MaxDiagnostics} diagnostics are accepted.");
        return diagnostics.Select(d =>
        {
            if (d is null || !Bounded(d.Code, 1, 64) || d.Severity is not ("error" or "warning") || !Bounded(d.Message, 1, 2000) ||
                !Bounded(d.Path, 0, 500) || (d.Recommendation is not null && !Bounded(d.Recommendation, 0, 2000)))
            {
                throw new InvalidWorkerResultException("A diagnostic is malformed or exceeds its limits.");
            }

            return d;
        }).ToList();
    }

    private static bool Bounded(string? value, int min, int max) =>
        value is not null && value.Length >= min && value.Length <= max && CanonicalJson.IsWellFormed(value);
}
