using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Infrastructure;

public sealed class EfArtifactRevocationStore(ProfilesDbContext database) : IArtifactRevocationStore
{
    public Task<ArtifactRevocation?> FindAsync(Guid artifactId, CancellationToken cancellationToken) =>
        database.ArtifactRevocations.AsNoTracking()
            .SingleOrDefaultAsync(r => r.ArtifactId == artifactId, cancellationToken);

    public async Task SaveAsync(
        ArtifactRevocation revocation, ModerationReview? review, CancellationToken cancellationToken)
    {
        database.ArtifactRevocations.Add(revocation);
        if (review is not null) database.ModerationReviews.Update(review);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrentUpdateException(exception);
        }
    }
}
