using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Infrastructure;

public sealed class EfBuildStore(ProfilesDbContext database) : IBuildStore
{
    private const int ClaimScanSize = 10;

    public async Task AddJobAsync(BuildJob job, CancellationToken cancellationToken)
    {
        database.BuildJobs.Add(job);
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task<BuildJob?> FindJobAsync(Guid jobId, CancellationToken cancellationToken) =>
        database.BuildJobs.Include(j => j.Attempts).SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);

    public async Task<ClaimedBuild?> ClaimNextAsync(string workerId, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        // Row locks are held until commit; concurrent workers skip them instead of waiting or double-claiming.
        var candidates = await database.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "BuildJobs"
            WHERE "Status" = 'queued' OR ("Status" = 'running' AND "LeaseExpiresAt" <= {now})
            ORDER BY "CreatedAt"
            LIMIT {ClaimScanSize}
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);

        ClaimedBuild? claimed = null;
        foreach (var id in candidates)
        {
            var job = await database.BuildJobs.Include(j => j.Attempts).SingleAsync(j => j.Id == id, cancellationToken);
            if (job.ResolveExpiredLease(now)) continue;
            if (!job.IsClaimable(now)) continue;
            var attempt = job.Claim(Guid.NewGuid(), workerId, now, lease);
            var revision = await database.Revisions.AsNoTracking().SingleAsync(r => r.Id == job.RevisionId, cancellationToken);
            claimed = new ClaimedBuild(job, attempt, revision);
            break;
        }

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return claimed;
    }

    public async Task SaveAsync(BuildJob job, ProfileArtifact? artifact, CancellationToken cancellationToken)
    {
        if (artifact is not null)
        {
            if (job.ReplayArtifactId is not null) database.Artifacts.Update(artifact);
            else database.Artifacts.Add(artifact);
        }
        try
        {
            // One SaveChanges is one transaction: the job result and its artifact commit together.
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrentUpdateException(exception);
        }
    }

    public Task<ProfileArtifact?> FindArtifactAsync(Guid artifactId, CancellationToken cancellationToken) =>
        database.Artifacts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == artifactId, cancellationToken);

    public Task<BuildJob?> FindActiveReplayAsync(Guid artifactId, CancellationToken cancellationToken) =>
        database.BuildJobs.AsNoTracking()
            .Where(j => j.ReplayArtifactId == artifactId &&
                (j.Status == BuildJobStatus.Queued || j.Status == BuildJobStatus.Running))
            .OrderByDescending(j => j.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ProfileArtifact?> FindLatestArtifactAsync(Guid profileId, CancellationToken cancellationToken) =>
        database.Artifacts.AsNoTracking()
            .Where(a => a.ProfileId == profileId)
            .OrderByDescending(a => a.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddPreviewSessionAsync(PreviewSession session, CancellationToken cancellationToken)
    {
        // Expired capabilities are useless; drop them while the preview index is hot.
        await database.PreviewSessions
            .Where(p => p.ExpiresAt < session.CreatedAt)
            .ExecuteDeleteAsync(cancellationToken);
        database.PreviewSessions.Add(session);
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task<(PreviewSession Session, ProfileArtifact Artifact)?> FindPreviewAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var found = await (from session in database.PreviewSessions.AsNoTracking()
                           join artifact in database.Artifacts.AsNoTracking() on session.ArtifactId equals artifact.Id
                           where session.TokenHash == tokenHash
                           select new { session, artifact }).SingleOrDefaultAsync(cancellationToken);
        return found is null ? null : (found.session, found.artifact);
    }
}
