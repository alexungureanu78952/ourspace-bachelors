using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

/// <summary>
/// Schedules a deterministic re-render of a cold published artifact from its saved recipe (immutable revision
/// source + the original build's content snapshot). The recipe is tiny; the expensive HTML is materialized only
/// when an owner previews or restores an older version.
/// </summary>
public sealed class ArtifactRenditionPlanner(IRevisionStore revisions, IBuildStore builds, TimeProvider clock)
{
    public async Task<BuildJob?> ScheduleAsync(
        Profile profile, Guid ownerId, ProfileArtifact artifact, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(artifact);
        if (!artifact.IsPurged) return null;

        var active = await builds.FindActiveReplayAsync(artifact.Id, cancellationToken);
        if (active is not null) return active;

        var sourceJob = await builds.FindJobAsync(artifact.BuildJobId, cancellationToken);
        var revision = await revisions.FindAsync(profile.Id, artifact.RevisionId, cancellationToken);
        if (sourceJob is null || revision is null) return null;

        var job = BuildJob.ScheduleReplay(
            Guid.NewGuid(), revision, ownerId, sourceJob.DataSnapshot, clock.GetUtcNow(),
            sourceJob.ContentVersion, artifact.Id);
        await builds.AddJobAsync(job, cancellationToken);
        return job;
    }
}
