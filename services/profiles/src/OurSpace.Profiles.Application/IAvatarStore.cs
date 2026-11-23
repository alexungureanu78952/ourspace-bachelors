using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public interface IAvatarStore
{
    Task AddJobAsync(AvatarJob job, CancellationToken cancellationToken);
    Task<AvatarJob?> FindJobAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>Atomically claims the oldest queued or lease-expired avatar job.</summary>
    Task<AvatarJob?> ClaimNextAsync(DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>Persists the job and, when present, its immutable asset in one transaction.</summary>
    Task SaveAsync(AvatarJob job, ProfileAsset? asset, CancellationToken cancellationToken);

    Task<ProfileAsset?> FindAssetAsync(Guid assetId, CancellationToken cancellationToken);
}
