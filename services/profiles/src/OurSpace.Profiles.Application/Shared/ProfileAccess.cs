using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

/// <summary>
/// The single caller-authorization point for private Profiles operations (ADR-013). Every operation checks live
/// account eligibility and the caller's account version before acting; ownership is resolved only after that check.
/// </summary>
public sealed class ProfileAccess(ICurrentUser currentUser, IProfileStore profiles, IAccountEligibilityService eligibility)
{
    public async Task<Guid> RequireUserAsync(CancellationToken cancellationToken)
    {
        var userId = RequireIdentity();
        if (currentUser.AccountVersion is not { } accountVersion || accountVersion < 1)
        {
            throw new UnauthorizedAccessException("A valid account version claim is required.");
        }

        var outcome = await eligibility.CheckAsync(userId, accountVersion, cancellationToken);
        return outcome switch
        {
            AccountEligibilityOutcome.Eligible => userId,
            AccountEligibilityOutcome.Unavailable => throw new EligibilityAuthorityUnavailableException(),
            _ => throw new UnauthorizedAccessException("The account is no longer eligible for private operations."),
        };
    }

    /// <summary>Returns the active profile when the caller owns it; null otherwise, so callers answer 404 without revealing existence.</summary>
    public async Task<(Guid UserId, Profile? Profile)> FindOwnedAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var userId = await RequireUserAsync(cancellationToken);
        return (userId, await FindOwnedForUserAsync(userId, profileId, cancellationToken));
    }

    public async Task<Profile?> FindOwnedForUserAsync(Guid userId, Guid profileId, CancellationToken cancellationToken)
    {
        var profile = await profiles.FindAsync(profileId, cancellationToken);
        return profile is not null && profile.IsOwnedBy(userId) ? profile : null;
    }

    private Guid RequireIdentity() =>
        currentUser.UserId is { } id && id != Guid.Empty
            ? id
            : throw new UnauthorizedAccessException("An authenticated user with a stable identifier is required.");
}
