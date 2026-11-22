using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record ProfileResponse(Guid Id, Guid OwnerId, string DisplayName, string Bio, DateTimeOffset CreatedAt);

public sealed class ProfileOperations(IProfileStore store, ICurrentUser currentUser, TimeProvider clock)
{
    private readonly ProfileAccess access = new(currentUser, store);

    public async Task<ProfileResponse> CreateAsync(string displayName, string bio, CancellationToken cancellationToken)
    {
        var ownerId = RequireUser();
        var profile = Profile.Create(Guid.NewGuid(), ownerId, displayName, bio, clock.GetUtcNow());
        await store.AddAsync(profile, cancellationToken);
        return ToResponse(profile);
    }

    public async Task<ProfileResponse?> GetAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        return profile is null ? null : ToResponse(profile);
    }

    public async Task<ProfileResponse?> GetMyAsync(CancellationToken cancellationToken)
    {
        var ownerId = RequireUser();
        var profile = await store.FindByOwnerAsync(ownerId, cancellationToken);
        return profile is null ? null : ToResponse(profile);
    }

    public async Task<ProfileResponse?> UpdateMyAsync(string displayName, string bio, CancellationToken cancellationToken)
    {
        var ownerId = RequireUser();
        var profile = await store.FindByOwnerAsync(ownerId, cancellationToken);
        if (profile is null) return null;
        profile.Update(displayName, bio);
        await store.UpdateAsync(profile, cancellationToken);
        return ToResponse(profile);
    }

    private Guid RequireUser() => access.RequireUser();

    private static ProfileResponse ToResponse(Profile profile) =>
        new(profile.Id, profile.OwnerId, profile.DisplayName, profile.Bio, profile.CreatedAt);
}
