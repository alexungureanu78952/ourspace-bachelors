using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public interface IProfileStore
{
    Task AddAsync(Profile profile, CancellationToken cancellationToken);
    Task<Profile?> FindAsync(Guid profileId, CancellationToken cancellationToken);
    Task<Profile?> FindByOwnerAsync(Guid ownerId, CancellationToken cancellationToken);
    /// <summary>Resolves a current handle or a retained alias to the profile that owns it.</summary>
    Task<Profile?> FindByHandleAsync(string handle, CancellationToken cancellationToken);
    Task UpdateAsync(Profile profile, CancellationToken cancellationToken);

    /// <summary>
    /// Persists a rename: retains the previous handle as an alias and removes any alias claimed by the new handle.
    /// The profile update and alias changes commit together.
    /// </summary>
    Task SaveHandleChangeAsync(
        Profile profile, string previousHandle, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Persists content with optimistic concurrency on the If-Match version.</summary>
    Task UpdateContentAsync(Profile profile, int expectedVersion, CancellationToken cancellationToken);
}
