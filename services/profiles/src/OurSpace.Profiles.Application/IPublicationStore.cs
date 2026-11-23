using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public interface IPublicationStore
{
    Task<ProfilePublication?> FindAsync(Guid profileId, CancellationToken cancellationToken);
    Task SaveAsync(ProfilePublication publication, PublicationAudit audit, PublicationValidation? validation, CancellationToken cancellationToken);
    Task<IReadOnlyList<PublicationAudit>> HistoryAsync(Guid profileId, CancellationToken cancellationToken);
}
