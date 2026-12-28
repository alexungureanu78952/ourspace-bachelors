using System.Text.Json;
using OurSpace.Content.Domain;

namespace OurSpace.Content.Application;

public sealed record MediaVariantSummary(
    string Name, string ContentType, int ByteSize, int? Width, int? Height, int? DurationMs);

public sealed record PostAttachmentSummary(
    Guid MediaId, string Kind, string? Alt, int? Width, int? Height, int? DurationMs,
    IReadOnlyList<MediaVariantSummary> Variants);

public sealed record PostAttachmentInput(Guid MediaId, string? Alt);

public sealed record PostAttachmentData(
    Guid PostId, int Position, Guid MediaId, string Kind, string? Alt, int? Width, int? Height,
    int? DurationMs, IReadOnlyList<MediaVariantSummary> Variants);

public sealed record MediaUploadResponse(Guid MediaId, string Kind, string Status);

public sealed record MediaResponse(
    Guid MediaId, string Kind, string Status, string ContentType, int OriginalSizeBytes,
    string? FailureReason, int? Width, int? Height, int? DurationMs,
    IReadOnlyList<MediaVariantSummary> Variants, string? AttachedPostId, DateTimeOffset CreatedAt);

public sealed record MediaClaim(
    Guid JobId, string Kind, string DeclaredContentType, long FencingToken, DateTimeOffset LeaseExpiresAt,
    string OriginalBase64);

public sealed record MediaVariantInput(
    string? Name, string? ContentType, string? Base64, int? Width, int? Height, int? DurationMs);

public sealed record MediaCompletionResult(Guid JobId, string Status, string? FailureReason);

public sealed record MediaDeliveryContent(byte[] Bytes, string ContentType, string Sha256);

/// <summary>Upload and worker-protocol retention settings for post media.</summary>
public sealed class MediaMaintenanceSettings
{
    public int RetentionHours { get; set; } = 24;
    public int IntervalMinutes { get; set; } = 60;
}

public sealed record PostResponse(
    Guid Id, Guid AuthorId, string? Title, string Body, string Audience, string Status, long Version,
    DateTimeOffset CreatedAt, DateTimeOffset? EditedAt, IReadOnlyList<PostAttachmentSummary> Attachments);

public sealed record PostPageResponse(IReadOnlyList<PostResponse> Items, string? NextCursor);

public sealed record CreatePostResult(PostResponse Post, bool Replayed);

public sealed record AuthorizedPostSummary(
    Guid PostId, Guid AuthorId, string? Title, string Body, string Audience,
    IReadOnlyList<PostAttachmentSummary> Attachments, DateTimeOffset CreatedAt, DateTimeOffset? EditedAt, long Version);

public sealed record AuthorizedPostItem(Guid PostId, bool Allowed, AuthorizedPostSummary? Post);

public sealed record AuthorizedPostsResponse(Guid ViewerId, IReadOnlyList<AuthorizedPostItem> Items);

public sealed record StoredIdempotencyRecord(
    Guid AuthorId, string Key, string RequestHash, string ResponseJson, DateTimeOffset CreatedAt);

public sealed record ContentOutboxEvent(
    Guid EventId, string EventType, Guid AggregateId, long AggregateVersion, DateTimeOffset OccurredAt,
    string CorrelationId, string? CausationId, string PayloadJson);

public static class ContentEventTypes
{
    public const string Exchange = "ourspace.content";
    public const string Producer = "content";
    public const int SchemaVersion = 1;
    public const string PostCreated = "content.post-created.v1";
    public const string PostUpdated = "content.post-updated.v1";
    public const string PostDeleted = "content.post-deleted.v1";
    public const string PostModerated = "content.post-moderated.v1";
}

public static class ContentJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}

public static class ContentEvents
{
    public static ContentOutboxEvent Create(
        string eventType, Guid aggregateId, long aggregateVersion, DateTimeOffset occurredAt, object payload) =>
        new(
            Guid.NewGuid(),
            eventType,
            aggregateId,
            aggregateVersion,
            occurredAt,
            System.Diagnostics.Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
            null,
            JsonSerializer.Serialize(payload, ContentJson.Options));
}

public static class PostResponseMapping
{
    public static PostResponse ToResponse(Post post, IReadOnlyList<PostAttachmentSummary> attachments) => new(
        post.Id,
        post.AuthorId,
        post.Title,
        post.Body,
        PostRules.AudienceName(post.Audience),
        PostRules.StatusName(post.Status),
        post.Version,
        post.CreatedAt,
        post.EditedAt,
        attachments);

    public static AuthorizedPostSummary ToAuthorizedSummary(
        Post post, IReadOnlyList<PostAttachmentSummary> attachments) => new(
        post.Id,
        post.AuthorId,
        post.Title,
        post.Body,
        PostRules.AudienceName(post.Audience),
        attachments,
        post.CreatedAt,
        post.EditedAt,
        post.Version);

    public static PostAttachmentSummary ToAttachmentSummary(
        Guid mediaId, string kind, string? alt, int? width, int? height, int? durationMs,
        IReadOnlyList<MediaVariantSummary> variants) => new(mediaId, kind, alt, width, height, durationMs, variants);

    public static IReadOnlyList<MediaVariantSummary> ToVariantSummaries(IEnumerable<MediaVariant> variants) =>
        variants.OrderBy(variant => variant.Name == "full" || variant.Name == "audio" || variant.Name == "video" ? 0 : 1)
            .Select(variant => new MediaVariantSummary(
                variant.Name, variant.ContentType, variant.ByteSize, variant.Width, variant.Height, variant.DurationMs))
            .ToList();
}
