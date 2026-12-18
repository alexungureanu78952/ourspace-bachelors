using Microsoft.EntityFrameworkCore;
using OurSpace.Hosting;

namespace OurSpace.Bff.Infrastructure;

/// <summary>
/// Applies one account lifecycle event to the BFF inbox/projection and removes only sessions older than the incoming
/// account version. A delayed event therefore cannot remove a fresh session issued after reactivation.
/// </summary>
public sealed class BffAccountLifecycleHandler(
    IDbContextFactory<SessionDbContext> factory, TimeProvider clock)
{
    public async Task<AccountLifecycleHandleResult> HandleAsync(
        AccountLifecycleEvent lifecycleEvent, CancellationToken cancellationToken)
    {
        await using var database = await factory.CreateDbContextAsync(cancellationToken);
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
        var applied = false;
        if (projection is null)
        {
            database.AccountStatusProjections.Add(new AccountStatusProjection
            {
                AccountId = lifecycleEvent.AccountId,
                Status = lifecycleEvent.Status,
                Version = lifecycleEvent.AccountVersion,
                UpdatedAt = now,
            });
            applied = true;
        }
        else if (lifecycleEvent.AccountVersion > projection.Version)
        {
            projection.Status = lifecycleEvent.Status;
            projection.Version = lifecycleEvent.AccountVersion;
            projection.UpdatedAt = now;
            applied = true;
        }

        if (applied)
        {
            await database.Sessions
                .Where(session => session.AccountId == lifecycleEvent.AccountId &&
                    session.AccountVersion < lifecycleEvent.AccountVersion)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return AccountLifecycleHandleResult.Ack;
    }
}
