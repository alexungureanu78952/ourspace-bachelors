using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

/// <summary>Another writer changed the job concurrently; the caller may re-read and retry or report a conflict.</summary>
public sealed class ConcurrentUpdateException(Exception inner) : Exception("The resource was changed concurrently.", inner);

public sealed record ClaimedBuild(BuildJob Job, BuildAttempt Attempt, ProfileRevision Revision);

public interface IBuildStore
{
    Task AddJobAsync(BuildJob job, CancellationToken cancellationToken);

    /// <summary>Loads the job with its attempts, tracked for update.</summary>
    Task<BuildJob?> FindJobAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically claims the oldest claimable job, skipping rows locked by other workers.
    /// Jobs found abandoned on the way are marked failed. Returns null when nothing is claimable.
    /// </summary>
    Task<ClaimedBuild?> ClaimNextAsync(string workerId, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>Persists job changes, plus the artifact when given, in one transaction. Throws <see cref="ConcurrentUpdateException"/> on a lost race.</summary>
    Task SaveAsync(BuildJob job, ProfileArtifact? artifact, CancellationToken cancellationToken);

    Task<ProfileArtifact?> FindArtifactAsync(Guid artifactId, CancellationToken cancellationToken);
    /// <summary>An active replay job for this artifact, if one is already being rendered.</summary>
    Task<BuildJob?> FindActiveReplayAsync(Guid artifactId, CancellationToken cancellationToken);
    /// <summary>The most recently built artifact for a profile, or null before the first successful build.</summary>
    Task<ProfileArtifact?> FindLatestArtifactAsync(Guid profileId, CancellationToken cancellationToken);
    Task AddPreviewSessionAsync(PreviewSession session, CancellationToken cancellationToken);
    Task<(PreviewSession Session, ProfileArtifact Artifact)?> FindPreviewAsync(string tokenHash, CancellationToken cancellationToken);
}
