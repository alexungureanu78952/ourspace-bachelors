using Microsoft.EntityFrameworkCore;
using Npgsql;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Infrastructure;

public sealed class EfGenerationStore(ProfilesDbContext database) : IGenerationStore
{
    private const int ClaimScanSize = 10;

    public async Task AddRunAsync(GenerationRun run, CancellationToken cancellationToken)
    {
        database.GenerationRuns.Add(run);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_GenerationRuns_ProfileId_Active" })
        {
            throw new GenerationLimitException("A generation is already in progress for this profile.");
        }
    }

    public Task<GenerationRun?> FindRunAsync(Guid runId, CancellationToken cancellationToken) =>
        database.GenerationRuns.Include(r => r.Steps).SingleOrDefaultAsync(r => r.Id == runId, cancellationToken);

    public async Task<(GenerationRun Run, GenerationStep Step)?> ClaimNextAsync(string workerId, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var candidates = await database.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "GenerationRuns"
            WHERE "Status" = 'queued' OR ("Status" = 'generating' AND "LeaseExpiresAt" <= {now})
            ORDER BY "CreatedAt"
            LIMIT {ClaimScanSize}
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);

        (GenerationRun, GenerationStep)? claimed = null;
        foreach (var id in candidates)
        {
            var run = await database.GenerationRuns.Include(r => r.Steps).SingleAsync(r => r.Id == id, cancellationToken);
            if (run.ResolveExpiredLease(now) || !run.IsClaimable(now)) continue;
            claimed = (run, run.Claim(Guid.NewGuid(), workerId, now, lease));
            break;
        }

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return claimed;
    }

    public Task<int> CountRunsSinceAsync(Guid ownerId, DateTimeOffset since, CancellationToken cancellationToken) =>
        database.GenerationRuns.CountAsync(r => r.OwnerId == ownerId && r.CreatedAt >= since, cancellationToken);

    public Task<bool> HasActiveRunAsync(Guid profileId, CancellationToken cancellationToken) =>
        database.GenerationRuns.AnyAsync(r => r.ProfileId == profileId &&
            (r.Status == GenerationRunStatus.Queued || r.Status == GenerationRunStatus.Generating || r.Status == GenerationRunStatus.Building),
            cancellationToken);

    public async Task SaveAsync(GenerationRun run, ProfileRevision? revision, BuildJob? build, CancellationToken cancellationToken)
    {
        if (revision is not null) database.Revisions.Add(revision);
        if (build is not null) database.BuildJobs.Add(build);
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
