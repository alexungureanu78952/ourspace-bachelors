using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record ProfileContentResponse(int Version, ProfileContent Content);

/// <summary>Raised when If-Match does not match the current content version (HTTP 412).</summary>
public sealed class ContentVersionMismatchException() : Exception("The content version does not match If-Match.");

/// <summary>Creator-facing profile content (profile-data-v2) reads and writes.</summary>
public sealed class ContentOperations(
    IProfileStore profiles, ICurrentUser currentUser, IAccountEligibilityService eligibility)
{
    private readonly ProfileAccess access = new(currentUser, profiles, eligibility);

    public async Task<ProfileContentResponse?> GetAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        return profile is null ? null : new ProfileContentResponse(profile.ContentVersion, profile.GetContent());
    }

    public async Task<ProfileContentResponse?> UpdateAsync(
        Guid profileId,
        int expectedVersion,
        ProfileContent content,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        if (profile.ContentVersion != expectedVersion) throw new ContentVersionMismatchException();
        profile.SetContent(content);
        await profiles.UpdateContentAsync(profile, expectedVersion, cancellationToken);
        return new ProfileContentResponse(profile.ContentVersion, profile.GetContent());
    }
}
