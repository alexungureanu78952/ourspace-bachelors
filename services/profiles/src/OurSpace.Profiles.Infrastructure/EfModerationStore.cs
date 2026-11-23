using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Infrastructure;

public sealed class EfModerationStore(ProfilesDbContext database) : IModerationStore
{
    public Task<ModerationReview?> FindAsync(Guid reviewId, CancellationToken cancellationToken) =>
        database.ModerationReviews.AsNoTracking().SingleOrDefaultAsync(r => r.Id == reviewId, cancellationToken);

    public Task<ModerationReview?> FindByArtifactAsync(
        Guid profileId, Guid artifactId, CancellationToken cancellationToken) =>
        database.ModerationReviews.AsNoTracking()
            .SingleOrDefaultAsync(r => r.ProfileId == profileId && r.ArtifactId == artifactId, cancellationToken);

    public async Task<ModerationReview?> ClaimNextAsync(
        DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken)
    {
        // A worker that never completed (for example because its request was malformed) must not leave a review
        // claimable-but-unclaimable forever. Once its lease expires and attempts are exhausted, hand it to a human.
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "ModerationReviews"
            SET "Status" = 'pending_human', "UpdatedAt" = {now}
            WHERE "Status" = 'pending_ai'
              AND "AiAttemptCount" >= {ModerationReview.MaxAiAttempts}
              AND ("LeaseExpiresAt" IS NULL OR "LeaseExpiresAt" <= {now})
            """, cancellationToken);

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var id = await database.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "ModerationReviews"
            WHERE "Status" = 'pending_ai'
              AND ("LeaseExpiresAt" IS NULL OR "LeaseExpiresAt" <= {now})
              AND "AiAttemptCount" < {ModerationReview.MaxAiAttempts}
            ORDER BY "CreatedAt"
            LIMIT 1
            FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(cancellationToken);
        ModerationReview? review = null;
        if (id != Guid.Empty)
        {
            review = await database.ModerationReviews.SingleAsync(r => r.Id == id, cancellationToken);
            review.Claim(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000 + Random.Shared.Next(1, 1000), now, lease);
            await database.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return review;
    }

    public Task SaveAsync(ModerationReview review, CancellationToken cancellationToken) =>
        SaveAsync(review, null, cancellationToken);

    public async Task SaveAsync(
        ModerationReview review, PublicationAudit? audit, CancellationToken cancellationToken)
    {
        database.ModerationReviews.Update(review);
        if (audit is not null) database.PublicationAudits.Add(audit);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrentUpdateException(exception);
        }
    }

    public async Task<IReadOnlyList<ModerationReview>> ListPendingHumanAsync(CancellationToken cancellationToken) =>
        await database.ModerationReviews.AsNoTracking()
            .Where(r => r.Status == ModerationStatus.PendingHuman)
            .OrderBy(r => r.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);
}
