using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Infrastructure;

public sealed class EfRevisionStore(ProfilesDbContext database) : IRevisionStore
{
    public async Task AddAsync(ProfileRevision revision, CancellationToken cancellationToken)
    {
        database.Revisions.Add(revision);
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task<ProfileRevision?> FindAsync(Guid profileId, Guid revisionId, CancellationToken cancellationToken) =>
        database.Revisions.AsNoTracking().SingleOrDefaultAsync(r => r.Id == revisionId && r.ProfileId == profileId, cancellationToken);

    public async Task<IReadOnlyList<ProfileRevision>> ListAsync(Guid profileId, long? beforeSequence, int limit, CancellationToken cancellationToken)
    {
        var query = database.Revisions.AsNoTracking().Where(r => r.ProfileId == profileId);
        if (beforeSequence is { } before) query = query.Where(r => r.Sequence < before);
        return await query.OrderByDescending(r => r.Sequence).Take(limit).ToListAsync(cancellationToken);
    }
}
