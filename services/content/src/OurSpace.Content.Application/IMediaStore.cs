using OurSpace.Content.Domain;

namespace OurSpace.Content.Application;

public interface IMediaStore
{
    Task AddAsync(MediaAsset media, CancellationToken cancellationToken);

    /// <summary>Finds a media asset with its variants (tracked for owner/worker operations).</summary>
    Task<MediaAsset?> FindAsync(Guid mediaId, CancellationToken cancellationToken);

    /// <summary>Finds a ready, unpurged asset attached to an active post with its variants for anonymous delivery.</summary>
    Task<MediaAsset?> FindDeliverableAsync(Guid mediaId, CancellationToken cancellationToken);

    Task<MediaAsset?> ClaimNextAsync(DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken);

    Task SaveAsync(MediaAsset media, CancellationToken cancellationToken);

    Task RemoveAsync(MediaAsset media, CancellationToken cancellationToken);

    Task<int> CollectGarbageAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
