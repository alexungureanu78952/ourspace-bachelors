using System.Text.Json;

namespace OurSpace.SocialGraph.Application;

public sealed record FriendRequestResponse(
    Guid Id, Guid RequesterId, Guid AddresseeId, string Status, DateTimeOffset CreatedAt, DateTimeOffset? RespondedAt);

public sealed record FriendResponse(Guid FriendshipId, Guid FriendId, DateTimeOffset Since);

public sealed record SendFriendRequestResponse(Guid RequestId, string Status, Guid? FriendshipId);

public sealed record AcceptFriendRequestResponse(Guid RequestId, Guid FriendshipId, Guid FriendId, DateTimeOffset Since);

public sealed record BlockResponse(Guid BlockId, Guid BlockedId, DateTimeOffset Since);

/// <summary>
/// Caller-visible relationship state. Whether the other account has blocked the caller is deliberately not
/// disclosed; actions that are blocked either way fail with the same generic forbidden response.
/// </summary>
public sealed record RelationshipResponse(
    Guid UserId, bool IsFriend, bool PendingIncoming, bool PendingOutgoing, bool BlockedByMe,
    Guid? PendingRequestId);

/// <summary>
/// Authoritative service-to-service relationship decision. <see cref="CanInteract"/> is true only for an accepted
/// friendship with no block in either direction. Unlike caller-visible responses, service callers receive
/// <see cref="BlockedEitherWay"/> so they can enforce blocking without disclosing it to end users.
/// </summary>
public sealed record RelationshipAuthorizationItem(
    Guid TargetId, bool IsFriend, bool BlockedEitherWay, bool CanInteract);

public sealed record RelationshipAuthorizationResponse(
    Guid ViewerId, IReadOnlyList<RelationshipAuthorizationItem> Items);

public static class SocialGraphEventTypes
{
    public const string Exchange = "ourspace.social-graph";
    public const string Producer = "social-graph";
    public const int SchemaVersion = 1;
    public const string FriendRequestCreated = "social-graph.friend-request-created.v1";
    public const string FriendRequestDeclined = "social-graph.friend-request-declined.v1";
    public const string FriendRequestCancelled = "social-graph.friend-request-cancelled.v1";
    public const string FriendshipEstablished = "social-graph.friendship-established.v1";
    public const string FriendshipRemoved = "social-graph.friendship-removed.v1";
    public const string UserBlocked = "social-graph.user-blocked.v1";
    public const string UserUnblocked = "social-graph.user-unblocked.v1";
}

public sealed record GraphOutboxEvent(
    Guid EventId, string EventType, Guid AggregateId, long AggregateVersion, DateTimeOffset OccurredAt,
    string CorrelationId, string? CausationId, string PayloadJson);

public static class SocialGraphEvents
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static GraphOutboxEvent Create(
        string eventType, Guid aggregateId, long aggregateVersion, DateTimeOffset occurredAt, object payload) =>
        new(
            Guid.NewGuid(),
            eventType,
            aggregateId,
            aggregateVersion,
            occurredAt,
            System.Diagnostics.Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
            null,
            JsonSerializer.Serialize(payload, Json));
}
