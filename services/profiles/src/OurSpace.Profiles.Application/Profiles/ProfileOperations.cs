using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record ProfileResponse(
    Guid Id, Guid OwnerId, string DisplayName, string Handle, string Bio, DateTimeOffset CreatedAt);

public sealed class ProfileOperations(
    IProfileStore store, ICurrentUser currentUser, IAccountEligibilityService eligibility, TimeProvider clock)
{
    private readonly ProfileAccess access = new(currentUser, store, eligibility);

    public Task<ProfileResponse> CreateAsync(string displayName, string bio, CancellationToken cancellationToken) =>
        CreateAsync(displayName, bio, null, cancellationToken);

    public async Task<ProfileResponse> CreateAsync(
        string displayName, string bio, string? handle, CancellationToken cancellationToken)
    {
        var ownerId = await access.RequireUserAsync(cancellationToken);
        var profile = Profile.Create(Guid.NewGuid(), ownerId, displayName, bio, handle, clock.GetUtcNow());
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
        var ownerId = await access.RequireUserAsync(cancellationToken);
        var profile = await store.FindByOwnerAsync(ownerId, cancellationToken);
        return profile is null ? null : ToResponse(profile);
    }

    public Task<ProfileResponse?> UpdateMyAsync(string displayName, string bio, CancellationToken cancellationToken) =>
        UpdateMyAsync(displayName, bio, null, cancellationToken);

    public async Task<ProfileResponse?> UpdateMyAsync(
        string displayName, string bio, string? handle, CancellationToken cancellationToken)
    {
        var ownerId = await access.RequireUserAsync(cancellationToken);
        var profile = await store.FindByOwnerAsync(ownerId, cancellationToken);
        if (profile is null) return null;
        var previousHandle = profile.Handle;
        profile.Update(displayName, bio, handle);
        if (handle is null)
        {
            await store.UpdateAsync(profile, cancellationToken);
        }
        else
        {
            await store.SaveHandleChangeAsync(profile, previousHandle, clock.GetUtcNow(), cancellationToken);
        }

        return ToResponse(profile);
    }

    public async Task<ProfileResponse?> UpdateHandleAsync(string handle, CancellationToken cancellationToken)
    {
        var ownerId = await access.RequireUserAsync(cancellationToken);
        var profile = await store.FindByOwnerAsync(ownerId, cancellationToken);
        if (profile is null) return null;
        var previousHandle = profile.Handle;
        profile.SetHandle(handle);
        await store.SaveHandleChangeAsync(profile, previousHandle, clock.GetUtcNow(), cancellationToken);
        return ToResponse(profile);
    }

    private static ProfileResponse ToResponse(Profile profile) =>
        new(profile.Id, profile.OwnerId, profile.DisplayName, profile.Handle, profile.Bio, profile.CreatedAt);
}
