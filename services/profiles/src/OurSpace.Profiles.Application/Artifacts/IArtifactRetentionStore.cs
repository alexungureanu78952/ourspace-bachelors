namespace OurSpace.Profiles.Application;

/// <summary>
/// Bounded retention policy for build artifacts. Published versions are kept as history rows forever (up to the
/// audit retention window) but their HTML bytes may be purged after the retention window; never-published builds
/// are deleted outright. The current publication and the latest build are always kept.
/// </summary>
public sealed record ArtifactRetentionPolicy(
    int PublishedVersionsToKeep,
    int PublishedDays,
    int UnpublishedDays,
    int AuditDays,
    int BatchSize);

public sealed record ArtifactRetentionResult(
    int PurgedArtifacts, int DeletedArtifacts, int DeletedAudits);

public interface IArtifactRetentionStore
{
    /// <summary>Runs one bounded retention pass. Returns the number of affected rows.</summary>
    Task<ArtifactRetentionResult> CollectAsync(
        ArtifactRetentionPolicy policy, DateTimeOffset now, CancellationToken cancellationToken);
}
