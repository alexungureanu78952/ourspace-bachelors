using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public interface IModerationStore
{
    Task<ModerationReview?> FindAsync(Guid reviewId, CancellationToken cancellationToken);
    Task<ModerationReview?> FindByArtifactAsync(Guid profileId, Guid artifactId, CancellationToken cancellationToken);
    Task<ModerationReview?> ClaimNextAsync(DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken);
    Task SaveAsync(ModerationReview review, CancellationToken cancellationToken);
    Task<IReadOnlyList<ModerationReview>> ListPendingHumanAsync(CancellationToken cancellationToken);
}
