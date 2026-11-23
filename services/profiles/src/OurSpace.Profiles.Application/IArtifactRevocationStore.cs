using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public interface IArtifactRevocationStore
{
    Task<ArtifactRevocation?> FindAsync(Guid artifactId, CancellationToken cancellationToken);

    /// <summary>Persists the revocation and, when present, the matching review update in one transaction.</summary>
    Task SaveAsync(
        ArtifactRevocation revocation, ModerationReview? review, CancellationToken cancellationToken);
}
