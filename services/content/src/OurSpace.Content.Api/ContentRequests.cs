using System.Text.Json.Serialization;

namespace OurSpace.Content.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PostAttachmentRequest(Guid? MediaId, string? Alt);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreatePostRequest(
    string? Title, string? Body, string? Audience, List<PostAttachmentRequest?>? Attachments);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdatePostRequest(string? Title, string? Body, string? Audience);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AuthorizePostsRequest(Guid? ViewerId, List<Guid>? PostIds);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MediaHeartbeatRequest(long? FencingToken);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MediaVariantInputRequest(
    string? Name, string? ContentType, string? Base64, int? Width, int? Height, int? DurationMs);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MediaCompletionRequest(
    long? FencingToken, bool? Succeeded, List<MediaVariantInputRequest?>? Variants, string? Reason);
