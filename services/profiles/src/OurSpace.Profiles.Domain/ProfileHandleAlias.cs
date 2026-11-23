namespace OurSpace.Profiles.Domain;

/// <summary>
/// A username retained after a rename. It redirects to the profile's current username until another account claims it,
/// at which point the alias row is deleted and the handle belongs to the new owner.
/// </summary>
public sealed class ProfileHandleAlias
{
    private ProfileHandleAlias() { }

    public string Handle { get; private set; } = string.Empty;
    public Guid ProfileId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ProfileHandleAlias Create(string handle, Guid profileId, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(handle))
            throw new ArgumentException("A handle is required.", nameof(handle));
        ArgumentOutOfRangeException.ThrowIfEqual(profileId, Guid.Empty);
        return new ProfileHandleAlias
        {
            Handle = handle.Trim().ToLowerInvariant(),
            ProfileId = profileId,
            CreatedAt = now.ToUniversalTime(),
        };
    }
}
