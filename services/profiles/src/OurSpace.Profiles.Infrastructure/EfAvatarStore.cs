using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Infrastructure;

public sealed class EfAvatarStore(ProfilesDbContext database) : IAvatarStore
{
    public async Task AddJobAsync(AvatarJob job, CancellationToken cancellationToken)
    {
        database.AvatarJobs.Add(job);
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task<AvatarJob?> FindJobAsync(Guid jobId, CancellationToken cancellationToken) =>
        database.AvatarJobs.SingleOrDefaultAsync(job => job.Id == jobId, cancellationToken);

    public async Task<AvatarJob?> ClaimNextAsync(
        DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var id = await database.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "AvatarJobs"
            WHERE "AttemptCount" < {AvatarJob.MaxAttempts}
              AND ("Status" = 'queued' OR ("Status" = 'processing' AND "LeaseExpiresAt" <= {now}))
            ORDER BY "CreatedAt"
            LIMIT 1
            FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(cancellationToken);

        AvatarJob? job = null;
        if (id != Guid.Empty)
        {
            job = await database.AvatarJobs.SingleAsync(item => item.Id == id, cancellationToken);
            job.Claim(
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000 + Random.Shared.Next(1, 1000),
                now, lease);
            await database.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return job;
    }

    public async Task SaveAsync(AvatarJob job, ProfileAsset? asset, CancellationToken cancellationToken)
    {
        database.AvatarJobs.Update(job);
        if (asset is not null) database.ProfileAssets.Add(asset);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrentUpdateException(exception);
        }
    }

    public Task<ProfileAsset?> FindAssetAsync(Guid assetId, CancellationToken cancellationToken) =>
        database.ProfileAssets.AsNoTracking()
            .SingleOrDefaultAsync(asset => asset.Id == assetId, cancellationToken);

    public Task<int> CollectGarbageAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM "ProfileAssets" asset
            WHERE asset."CreatedAt" < {cutoff}
              AND NOT EXISTS (
                  SELECT 1 FROM "Profiles" profile
                  WHERE profile."Content" IS NOT NULL
                    AND profile."Content"->'avatar'->>'assetId' =
                        replace(asset."Id"::text, '-', ''))
              AND NOT EXISTS (
                  SELECT 1
                  FROM "ProfilePublications" publication
                  JOIN "ProfileArtifacts" artifact ON publication."ArtifactId" = artifact."Id"
                  WHERE artifact."AvatarAssetId" = asset."Id")
            """, cancellationToken);
}
