using OurSpace.SocialGraph.Domain;

namespace OurSpace.SocialGraph.Application;

/// <summary>Caller-eligibility check shared by all private social-graph operations.</summary>
public sealed class GraphAccess(ICurrentUser currentUser, IIdentityAccountClient accounts)
{
    public async Task<Guid> RequireUserAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user with a stable identifier is required.");
        if (currentUser.AccountVersion is not { } accountVersion || accountVersion < 1)
            throw new UnauthorizedAccessException("A valid account version claim is required.");

        var outcome = await accounts.CheckAsync(userId, accountVersion, cancellationToken);
        return outcome switch
        {
            AccountEligibilityOutcome.Eligible => userId,
            AccountEligibilityOutcome.Unavailable => throw new GraphEligibilityUnavailableException(),
            _ => throw new UnauthorizedAccessException("The account is no longer eligible for private operations."),
        };
    }

    public async Task<RemoteAccountStatus> RequireActiveTargetAsync(Guid targetId, CancellationToken cancellationToken)
    {
        var lookup = await accounts.GetStatusAsync(targetId, cancellationToken);
        if (lookup.Outcome == RemoteAccountLookupOutcome.Unavailable) throw new GraphEligibilityUnavailableException();
        if (lookup.Account is not { Eligible: true })
            throw new GraphTargetUnavailableException("This account cannot receive friend requests.");
        return lookup.Account;
    }

    public async Task RequireExistingTargetAsync(Guid targetId, CancellationToken cancellationToken)
    {
        var lookup = await accounts.GetStatusAsync(targetId, cancellationToken);
        if (lookup.Outcome == RemoteAccountLookupOutcome.Unavailable) throw new GraphEligibilityUnavailableException();
        if (lookup.Account is null) throw new GraphNotFoundException("Account not found.");
    }
}
