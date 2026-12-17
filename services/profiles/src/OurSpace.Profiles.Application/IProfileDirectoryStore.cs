using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record ProfileSummary(Guid OwnerId, string Handle, string DisplayName, string? AvatarAssetId);

/// <summary>
/// Read-only directory queries used by the trusted application (for example social-graph people search).
/// Implementations must only return the single active profile per owner and exclude inactive accounts.
/// </summary>
public interface IProfileDirectoryStore
{
    Task<IReadOnlyList<Profile>> SearchAsync(
        string query, Guid excludeOwnerId, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<Profile>> FindByOwnersAsync(
        IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken);
}
