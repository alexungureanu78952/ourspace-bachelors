using Microsoft.EntityFrameworkCore;
using OurSpace.Content.Application;
using OurSpace.Content.Domain;

namespace OurSpace.Content.Infrastructure;

public sealed class EfMediaStore(ContentDbContext database) : IMediaStore
{
    public async Task AddAsync(MediaAsset media, CancellationToken cancellationToken)
    {
        database.MediaAssets.Add(media);
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task<MediaAsset?> FindAsync(Guid mediaId, CancellationToken cancellationToken) =>
        database.MediaAssets.Include(media => media.Variants)
            .SingleOrDefaultAsync(media => media.Id == mediaId, cancellationToken);

    public async Task<MediaAsset?> FindDeliverableAsync(Guid mediaId, CancellationToken cancellationToken)
    {
        var media = await database.MediaAssets.AsNoTracking().Include(item => item.Variants)
            .SingleOrDefaultAsync(item => item.Id == mediaId, cancellationToken);
        if (media is null || media.Status != MediaStatus.Ready || media.PurgedAt is not null) return null;
        var attachedToActivePost = await database.PostMedia.AsNoTracking()
            .AnyAsync(attachment => attachment.MediaId == mediaId &&
                database.Posts.Any(post => post.Id == attachment.PostId && post.Status == PostStatus.Active),
                cancellationToken);
        return attachedToActivePost ? media : null;
    }

    public async Task<MediaAsset?> ClaimNextAsync(
        DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var id = await database.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "MediaAssets"
            WHERE "AttemptCount" < {MediaAsset.MaxAttempts}
              AND ("Status" = 'queued' OR ("Status" = 'processing' AND "LeaseExpiresAt" <= {now}))
            ORDER BY "CreatedAt"
            LIMIT 1
            FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(cancellationToken);
        MediaAsset? media = null;
        if (id != Guid.Empty)
        {
            media = await database.MediaAssets.SingleAsync(item => item.Id == id, cancellationToken);
            media.Claim(
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000 + Random.Shared.Next(1, 1000),
                now, lease);
            await database.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return media;
    }

    public async Task SaveAsync(MediaAsset media, CancellationToken cancellationToken)
    {
        foreach (var variant in media.Variants)
        {
            if (database.Entry(variant).State == EntityState.Detached) database.MediaVariants.Add(variant);
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new MediaConflictException("The media was changed concurrently.");
        }
    }

    public async Task RemoveAsync(MediaAsset media, CancellationToken cancellationToken)
    {
        database.MediaAssets.Remove(media);
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task<int> CollectGarbageAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM "MediaAssets" media
            WHERE (media."PurgedAt" IS NOT NULL AND media."PurgedAt" < {cutoff})
               OR (media."AttachedPostId" IS NULL AND media."CreatedAt" < {cutoff})
            """, cancellationToken);
}
