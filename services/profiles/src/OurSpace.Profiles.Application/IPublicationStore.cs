using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public interface IPublicationStore
{
    Task<ProfilePublication?> FindAsync(Guid profileId, CancellationToken cancellationToken);
    Task SaveAsync(
        ProfilePublication publication,
        PublicationAudit audit,
        PublicationValidation? validation,
        ModerationReview? review,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<PublicationAudit>> HistoryAsync(Guid profileId, CancellationToken cancellationToken);
    /// <summary>True when the artifact appears as the result of at least one past publication change.</summary>
    Task<bool> WasPublishedAsync(Guid profileId, Guid artifactId, CancellationToken cancellationToken);
}
