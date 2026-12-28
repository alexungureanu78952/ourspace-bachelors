using OurSpace.Content.Domain;

namespace OurSpace.Content.Application;

/// <summary>Shared live caller-eligibility check for content operations.</summary>
public sealed class ContentAccess(ICurrentUser currentUser, IIdentityAccountClient identity)
{
    public async Task<Guid> RequireUserAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user with a stable identifier is required.");
        if (currentUser.AccountVersion is not { } accountVersion || accountVersion < 1)
            throw new UnauthorizedAccessException("A valid account version claim is required.");
        var outcome = await identity.CheckAsync(userId, accountVersion, cancellationToken);
        return outcome switch
        {
            AccountEligibilityOutcome.Eligible => userId,
            AccountEligibilityOutcome.Unavailable => throw new ContentDependencyUnavailableException(
                "Account eligibility could not be verified."),
            _ => throw new UnauthorizedAccessException("The account is no longer eligible for private operations."),
        };
    }
}
