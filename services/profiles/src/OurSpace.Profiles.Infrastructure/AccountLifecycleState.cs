using Microsoft.EntityFrameworkCore;
using OurSpace.Hosting;

namespace OurSpace.Profiles.Infrastructure;

public sealed class AccountStatusProjection
{
    public Guid AccountId { get; set; }
    public string Status { get; set; } = "Active";
    public long Version { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AccountLifecycleInboxMessage
{
    public Guid EventId { get; set; }
    public Guid AccountId { get; set; }
    public long AccountVersion { get; set; }
    public DateTimeOffset ProcessedAt { get; set; }
}

/// <summary>
/// Applies one account lifecycle event to Profiles' local projection. The inbox record and projection update commit
/// in one transaction; duplicate event IDs and stale versions never overwrite newer state.
/// </summary>
public sealed class ProfilesAccountLifecycleHandler(ProfilesDbContext database, TimeProvider clock)
{
    public async Task<AccountLifecycleHandleResult> HandleAsync(
        AccountLifecycleEvent lifecycleEvent, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (await database.AccountLifecycleInboxMessages
                .AnyAsync(message => message.EventId == lifecycleEvent.EventId, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return AccountLifecycleHandleResult.Ack;
        }

        var now = clock.GetUtcNow();
        database.AccountLifecycleInboxMessages.Add(new AccountLifecycleInboxMessage
        {
            EventId = lifecycleEvent.EventId,
            AccountId = lifecycleEvent.AccountId,
            AccountVersion = lifecycleEvent.AccountVersion,
            ProcessedAt = now,
        });
        var projection = await database.AccountStatusProjections
            .SingleOrDefaultAsync(item => item.AccountId == lifecycleEvent.AccountId, cancellationToken);
        if (projection is null)
        {
            database.AccountStatusProjections.Add(new AccountStatusProjection
            {
                AccountId = lifecycleEvent.AccountId,
                Status = lifecycleEvent.Status,
                Version = lifecycleEvent.AccountVersion,
                UpdatedAt = now,
            });
        }
        else if (lifecycleEvent.AccountVersion > projection.Version)
        {
            projection.Status = lifecycleEvent.Status;
            projection.Version = lifecycleEvent.AccountVersion;
            projection.UpdatedAt = now;
        }

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return AccountLifecycleHandleResult.Ack;
    }
}
