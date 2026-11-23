using System.Diagnostics;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record PublicationResponse(
    Guid ProfileId, Guid? ArtifactId, int Version, DateTimeOffset? UpdatedAt, Guid? UpdatedBy);

public sealed record PublicationAuditResponse(
    Guid Id, Guid ProfileId, Guid ActorId, string Action, Guid? PreviousArtifactId, Guid? NewArtifactId,
    int PublicationVersion, DateTimeOffset CreatedAt, string CorrelationId);

public sealed class PublicationVersionMismatchException()
    : Exception("The publication version does not match If-Match.");

public sealed class PublicationRejectedException(string message) : Exception(message);

/// <summary>
/// Owner-facing publication pointer. Publication never rebuilds or mutates artifacts; it selects an existing
/// eligible artifact, advances the version and writes an audit record in the same transaction (ADR-003, ADR-013).
/// </summary>
public sealed class PublicationOperations(
    IProfileStore profiles, IBuildStore builds, IPublicationStore publications, ICurrentUser currentUser, TimeProvider clock)
{
    private static readonly HashSet<string> AcceptedPolicyVersions =
        new(StringComparer.Ordinal) { "profile-policy-v1", "profile-policy-v2" };

    private readonly ProfileAccess access = new(currentUser, profiles);

    public async Task<PublicationResponse?> GetAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var publication = await publications.FindAsync(profile.Id, cancellationToken);
        return publication is null ? null : ToResponse(publication);
    }

    public async Task<IReadOnlyList<PublicationAuditResponse>?> HistoryAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var history = await publications.HistoryAsync(profile.Id, cancellationToken);
        return history.Select(a => new PublicationAuditResponse(
            a.Id, a.ProfileId, a.ActorId, a.Action, a.PreviousArtifactId, a.NewArtifactId,
            a.PublicationVersion, a.CreatedAt, a.CorrelationId)).ToList();
    }

    /// <summary>Publishes an artifact, or unpublishes with <paramref name="artifactId"/> null.</summary>
    public async Task<PublicationResponse?> SetAsync(
        Guid profileId, Guid? artifactId, int expectedVersion, CancellationToken cancellationToken)
    {
        var (userId, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var publication = await publications.FindAsync(profile.Id, cancellationToken);
        if (publication is null) return null;
        if (publication.Version != expectedVersion) throw new PublicationVersionMismatchException();

        ProfileArtifact? artifact = null;
        if (artifactId is { } id)
        {
            artifact = await builds.FindArtifactAsync(id, cancellationToken);
            if (artifact is null || artifact.ProfileId != profile.Id)
            {
                throw new PublicationRejectedException("artifactId must reference a build of this profile.");
            }

            if (!AcceptedPolicyVersions.Contains(artifact.PolicyVersion))
            {
                throw new PublicationRejectedException("The artifact's policy version is not accepted for publication.");
            }

            if (artifact.ArtifactFormatVersion is not ("profile-artifact-v1" or "profile-artifact-v2"))
            {
                throw new PublicationRejectedException("The artifact format is not accepted for publication.");
            }
        }

        var now = clock.GetUtcNow();
        var previousArtifactId = publication.ArtifactId;
        var action = artifactId is null
            ? "unpublish"
            : "publish";
        if (artifact is not null && previousArtifactId is { } previousId && previousId != artifact.Id)
        {
            var previous = await builds.FindArtifactAsync(previousId, cancellationToken);
            if (previous is not null && artifact.CreatedAt < previous.CreatedAt) action = "rollback";
        }

        publication.SetArtifact(artifactId, userId, now);
        var audit = PublicationAudit.Create(
            profile.Id, userId, action, previousArtifactId, artifactId, publication.Version, now,
            Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"));
        try
        {
            await publications.SaveAsync(publication, audit, cancellationToken);
        }
        catch (ConcurrentUpdateException)
        {
            throw new PublicationVersionMismatchException();
        }

        return ToResponse(publication);
    }

    private static PublicationResponse ToResponse(ProfilePublication publication) => new(
        publication.ProfileId, publication.ArtifactId, publication.Version,
        publication.UpdatedAt, publication.UpdatedBy);
}
