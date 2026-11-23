using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public interface IProfileStore
{
    Task AddAsync(Profile profile, CancellationToken cancellationToken);
    Task<Profile?> FindAsync(Guid profileId, CancellationToken cancellationToken);
    Task<Profile?> FindByOwnerAsync(Guid ownerId, CancellationToken cancellationToken);
    Task<Profile?> FindByHandleAsync(string handle, CancellationToken cancellationToken);
    Task UpdateAsync(Profile profile, CancellationToken cancellationToken);

    /// <summary>Persists content with optimistic concurrency on the If-Match version.</summary>
    Task UpdateContentAsync(Profile profile, int expectedVersion, CancellationToken cancellationToken);
}
