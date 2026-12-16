using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Infrastructure;

public sealed class EfPublicationStore(ProfilesDbContext database) : IPublicationStore
{
    public Task<ProfilePublication?> FindAsync(Guid profileId, CancellationToken cancellationToken) =>
        database.Publications.AsNoTracking().SingleOrDefaultAsync(p => p.ProfileId == profileId, cancellationToken);

    public async Task SaveAsync(
        ProfilePublication publication,
        PublicationAudit audit,
        PublicationValidation? validation,
        ModerationReview? review,
        CancellationToken cancellationToken)
    {
        var entry = database.Publications.Update(publication);
        entry.Property(p => p.Version).OriginalValue = publication.Version - 1;
        if (validation is not null) database.PublicationValidations.Add(validation);
        if (review is not null) database.ModerationReviews.Add(review);
        database.PublicationAudits.Add(audit);
        try
        {
            // The pointer and its audit record commit together.
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrentUpdateException(exception);
        }
    }

    public async Task<IReadOnlyList<PublicationAudit>> HistoryAsync(Guid profileId, CancellationToken cancellationToken) =>
        await database.PublicationAudits.AsNoTracking()
            .Where(a => a.ProfileId == profileId)
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.PublicationVersion)
            .Take(50)
            .ToListAsync(cancellationToken);

    public Task<bool> WasPublishedAsync(Guid profileId, Guid artifactId, CancellationToken cancellationToken) =>
        database.PublicationAudits.AsNoTracking()
            .AnyAsync(a => a.ProfileId == profileId && a.NewArtifactId == artifactId, cancellationToken);
}
