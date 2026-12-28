using OurSpace.Content.Domain;

namespace OurSpace.Content.Application;

public interface ICurrentUser
{
    Guid? UserId { get; }
    long? AccountVersion { get; }
}

public enum AccountEligibilityOutcome
{
    Eligible,
    Ineligible,
    Missing,
    Unavailable,
}

public enum AccountStatusOutcome
{
    Found,
    Missing,
    Unavailable,
}

public sealed record RemoteAccountStatus(Guid AccountId, string Status, long Version, bool Eligible);

public sealed record RemoteAccountLookup(AccountStatusOutcome Outcome, RemoteAccountStatus? Account);

/// <summary>Live Identity eligibility and status checks; never cached by the application.</summary>
public interface IIdentityAccountClient
{
    Task<AccountEligibilityOutcome> CheckAsync(Guid accountId, long accountVersion, CancellationToken cancellationToken);

    Task<RemoteAccountLookup> GetStatusAsync(Guid accountId, CancellationToken cancellationToken);
}

public sealed record RelationshipAuthorization(Guid TargetId, bool IsFriend, bool BlockedEitherWay, bool CanInteract);

/// <summary>Authoritative Social Graph relationship/block decisions for trusted Content service calls.</summary>
public interface ISocialGraphClient
{
    Task<IReadOnlyList<RelationshipAuthorization>> EvaluateAsync(
        Guid viewerId, IReadOnlyCollection<Guid> targetIds, CancellationToken cancellationToken);
}

public interface IPostStore
{
    Task<Post?> FindPostAsync(Guid postId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Post>> FindPostsAsync(IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<Post>> ListByAuthorAsync(
        Guid authorId, IReadOnlyCollection<PostStatus> statuses, IReadOnlyCollection<PostAudience>? audiences,
        PostCursor? cursor, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<MediaAsset>> FindMediaForAttachmentAsync(
        IReadOnlyCollection<Guid> mediaIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<MediaAsset>> FindAttachedMediaAsync(Guid postId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PostAttachmentData>> ListAttachmentsAsync(
        IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken);

    void StagePostAttachment(Guid postId, Guid mediaId, int position, string? alt);

    Task<StoredIdempotencyRecord?> FindIdempotencyAsync(
        Guid authorId, string key, CancellationToken cancellationToken);

    Task RemoveIdempotencyAsync(Guid authorId, string key, CancellationToken cancellationToken);

    void StagePost(Post post);

    void StageOutbox(ContentOutboxEvent contentEvent);

    void StageIdempotency(StoredIdempotencyRecord record);

    void ClearTracking();

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed class PostIdempotencyRaceException() : Exception("The idempotency key was recorded concurrently.");
