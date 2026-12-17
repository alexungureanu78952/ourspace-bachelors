using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using OurSpace.Hosting;

namespace OurSpace.Identity.Infrastructure;

/// <summary>
/// Applies a versioned account-lifecycle transition, revokes its grants and writes the integration outbox event
/// in one local database transaction.
/// </summary>
public sealed class AccountLifecycleService(IdentityStoreContext database, TimeProvider clock)
{
    public async Task<AccountTransition> TransitionAsync(
        Guid accountId,
        long expectedVersion,
        AccountStatus target,
        string? correlationId,
        string? causationId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var account = await database.Users.SingleOrDefaultAsync(user => user.Id == accountId, cancellationToken)
            ?? throw new AccountTransitionException("Account not found.");
        var transition = AccountLifecycle.Transition(account, expectedVersion, target);
        if (!transition.Changed)
        {
            await transaction.CommitAsync(cancellationToken);
            return transition;
        }

        var now = clock.GetUtcNow();
        // Rotating the security stamp invalidates existing Identity cookie sessions as well as protocol grants.
        account.SecurityStamp = Guid.NewGuid().ToString("N");
        var subject = account.Id.ToString();
        var authorizations = await database.Set<OpenIddictEntityFrameworkCoreAuthorization>()
            .Where(authorization => authorization.Subject == subject &&
                authorization.Status != OpenIddictConstants.Statuses.Revoked)
            .ToListAsync(cancellationToken);
        foreach (var authorization in authorizations)
        {
            authorization.Status = OpenIddictConstants.Statuses.Revoked;
        }

        database.OutboxMessages.Add(new IdentityOutboxMessage
        {
            EventId = Guid.NewGuid(),
            EventType = AccountLifecycleProtocol.EventType,
            SchemaVersion = AccountLifecycleProtocol.SchemaVersion,
            Producer = AccountLifecycleProtocol.Producer,
            AccountId = account.Id,
            AccountVersion = transition.Version,
            OccurredAt = now,
            CorrelationId = string.IsNullOrWhiteSpace(correlationId)
                ? Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N")
                : correlationId,
            CausationId = string.IsNullOrWhiteSpace(causationId) ? null : causationId,
            Payload = JsonSerializer.Serialize(new { status = transition.Status.ToString() }),
        });
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new AccountLifecycleConflictException("The account changed concurrently: " + exception.Message);
        }

        await transaction.CommitAsync(cancellationToken);
        return transition;
    }
}
