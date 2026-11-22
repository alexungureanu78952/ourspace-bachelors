using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

/// <summary>
/// The single caller-authorization point for private Profiles operations (ADR-013).
/// The account-eligibility check from docs/ACCOUNT_LIFECYCLE.md is to be added here, not in endpoints or adapters.
/// </summary>
public sealed class ProfileAccess(ICurrentUser currentUser, IProfileStore profiles)
{
    public Guid RequireUser() =>
        currentUser.UserId is { } id && id != Guid.Empty
            ? id
            : throw new UnauthorizedAccessException("An authenticated user with a stable identifier is required.");

    /// <summary>Returns the active profile when the caller owns it; null otherwise, so callers answer 404 without revealing existence.</summary>
    public async Task<(Guid UserId, Profile? Profile)> FindOwnedAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        var profile = await profiles.FindAsync(profileId, cancellationToken);
        return (userId, profile is not null && profile.IsOwnedBy(userId) ? profile : null);
    }
}
