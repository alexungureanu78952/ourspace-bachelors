using OurSpace.Content.Domain;

namespace OurSpace.Content.Application;

public sealed class MediaOperations(
    IMediaStore store, ICurrentUser currentUser, IIdentityAccountClient identity, TimeProvider clock)
{
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(300);
    private readonly ContentAccess access = new(currentUser, identity);

    public async Task<MediaUploadResponse> UploadAsync(
        MediaKind kind, string contentType, byte[] bytes, CancellationToken cancellationToken)
    {
        var ownerId = await access.RequireUserAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var media = MediaAsset.Create(Guid.NewGuid(), ownerId, kind, contentType, bytes, now);
        await store.AddAsync(media, cancellationToken);
        return new MediaUploadResponse(media.Id, MediaPolicy.KindName(media.Kind), MediaPolicy.StatusName(media.Status));
    }

    public async Task<MediaResponse> GetAsync(Guid mediaId, CancellationToken cancellationToken)
    {
        var ownerId = await access.RequireUserAsync(cancellationToken);
        var media = await store.FindAsync(mediaId, cancellationToken);
        if (media is null || media.OwnerId != ownerId) throw new MediaNotFoundException("Media not found.");
        return new MediaResponse(
            media.Id,
            MediaPolicy.KindName(media.Kind),
            MediaPolicy.StatusName(media.Status),
            media.DeclaredContentType,
            media.OriginalSizeBytes,
            media.FailureReason,
            media.Width,
            media.Height,
            media.DurationMs,
            PostResponseMapping.ToVariantSummaries(media.Variants),
            media.AttachedPostId?.ToString("D"),
            media.CreatedAt);
    }

    public async Task DeleteAsync(Guid mediaId, CancellationToken cancellationToken)
    {
        var ownerId = await access.RequireUserAsync(cancellationToken);
        var media = await store.FindAsync(mediaId, cancellationToken);
        if (media is null || media.OwnerId != ownerId) throw new MediaNotFoundException("Media not found.");
        if (media.AttachedPostId is not null)
            throw new MediaConflictException("Attached media cannot be deleted separately.");
        await store.RemoveAsync(media, cancellationToken);
    }

    public async Task<MediaClaim?> ClaimAsync(CancellationToken cancellationToken)
    {
        var media = await store.ClaimNextAsync(clock.GetUtcNow(), Lease, cancellationToken);
        if (media is null) return null;
        return new MediaClaim(
            media.Id,
            MediaPolicy.KindName(media.Kind),
            media.DeclaredContentType,
            media.FencingToken,
            media.LeaseExpiresAt!.Value,
            Convert.ToBase64String(media.OriginalBytes));
    }

    public async Task HeartbeatAsync(Guid jobId, long fencingToken, CancellationToken cancellationToken)
    {
        var media = await store.FindAsync(jobId, cancellationToken) ?? throw new StaleMediaLeaseException();
        media.Heartbeat(fencingToken, clock.GetUtcNow(), Lease);
        await store.SaveAsync(media, cancellationToken);
    }

    public async Task<MediaCompletionResult> CompleteAsync(
        Guid jobId, long fencingToken, bool succeeded, IReadOnlyList<MediaVariantInput>? variants, string? reason,
        CancellationToken cancellationToken)
    {
        var media = await store.FindAsync(jobId, cancellationToken) ?? throw new StaleMediaLeaseException();
        var now = clock.GetUtcNow();
        if (!succeeded)
        {
            media.Fail(fencingToken, reason ?? "The media could not be processed.", now);
            await store.SaveAsync(media, cancellationToken);
            return new MediaCompletionResult(media.Id, MediaPolicy.StatusName(media.Status), media.FailureReason);
        }

        if (variants is null || variants.Count == 0)
            throw new InvalidMediaWorkerResultException("A successful media report must include variants.");
        try
        {
            var created = new List<MediaVariant>(variants.Count);
            foreach (var input in variants)
            {
                if (string.IsNullOrWhiteSpace(input.Name) || string.IsNullOrWhiteSpace(input.ContentType) ||
                    string.IsNullOrWhiteSpace(input.Base64))
                    throw new InvalidMediaWorkerResultException("Each variant requires a name, content type and bytes.");
                byte[] bytes;
                try
                {
                    bytes = Convert.FromBase64String(input.Base64);
                }
                catch (FormatException)
                {
                    throw new InvalidMediaWorkerResultException("A variant payload is not valid base64.");
                }

                try
                {
                    created.Add(MediaVariant.Create(
                        Guid.NewGuid(), media.Id, input.Name.Trim(), input.ContentType.Trim(), bytes,
                        input.Width, input.Height, input.DurationMs, now));
                }
                catch (MediaValidationException exception)
                {
                    throw new InvalidMediaWorkerResultException(exception.Message);
                }
            }

            media.Complete(fencingToken, created, now);
            await store.SaveAsync(media, cancellationToken);
            return new MediaCompletionResult(media.Id, MediaPolicy.StatusName(media.Status), media.FailureReason);
        }
        catch (InvalidMediaWorkerResultException exception)
        {
            media.Fail(fencingToken, exception.Message, now);
            await store.SaveAsync(media, cancellationToken);
            throw;
        }
    }

    public async Task<MediaDeliveryContent?> FindDeliveryAsync(
        Guid mediaId, string variantName, CancellationToken cancellationToken)
    {
        var media = await store.FindDeliverableAsync(mediaId, cancellationToken);
        if (media is null) return null;
        var variant = media.Variants.SingleOrDefault(item => string.Equals(item.Name, variantName, StringComparison.Ordinal));
        return variant is null
            ? null
            : new MediaDeliveryContent(variant.Bytes, variant.ContentType, variant.Sha256);
    }
}
