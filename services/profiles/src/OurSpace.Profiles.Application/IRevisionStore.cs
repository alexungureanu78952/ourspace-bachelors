using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public interface IRevisionStore
{
    Task AddAsync(ProfileRevision revision, CancellationToken cancellationToken);
    Task<ProfileRevision?> FindAsync(Guid profileId, Guid revisionId, CancellationToken cancellationToken);

    /// <summary>Newest first. Returns at most <paramref name="limit"/> revisions with Sequence below <paramref name="beforeSequence"/> when given.</summary>
    Task<IReadOnlyList<ProfileRevision>> ListAsync(Guid profileId, long? beforeSequence, int limit, CancellationToken cancellationToken);
}
