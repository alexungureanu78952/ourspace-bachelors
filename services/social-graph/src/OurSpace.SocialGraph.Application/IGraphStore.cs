using OurSpace.SocialGraph.Domain;

namespace OurSpace.SocialGraph.Application;

public interface IGraphStore
{
    Task<IReadOnlyList<FriendRequest>> ListIncomingRequestsAsync(Guid addresseeId, CancellationToken cancellationToken);

    Task<IReadOnlyList<FriendRequest>> ListOutgoingRequestsAsync(Guid requesterId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Friendship>> ListFriendshipsAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserBlock>> ListBlocksAsync(Guid blockerId, CancellationToken cancellationToken);

    Task<FriendRequest?> FindRequestAsync(Guid requestId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Friendship>> FindFriendshipsWithAsync(
        Guid userId, IReadOnlyCollection<Guid> otherIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<FriendRequest>> FindPendingRequestsWithAsync(
        Guid userId, IReadOnlyCollection<Guid> otherIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserBlock>> FindBlocksByAsync(
        Guid blockerId, IReadOnlyCollection<Guid> blockedIds, CancellationToken cancellationToken);

    Task<IGraphTransaction> BeginPairTransactionAsync(
        Guid userA, Guid userB, CancellationToken cancellationToken);

    Task<FriendRequest?> FindPendingRequestBetweenAsync(Guid userA, Guid userB, CancellationToken cancellationToken);

    Task<IReadOnlyList<FriendRequest>> FindPendingRequestsBetweenAsync(
        Guid userA, Guid userB, CancellationToken cancellationToken);

    Task<Friendship?> FindFriendshipAsync(Guid userA, Guid userB, CancellationToken cancellationToken);

    Task<UserBlock?> FindBlockAsync(Guid blockerId, Guid blockedId, CancellationToken cancellationToken);

    Task<bool> IsBlockedEitherWayAsync(Guid userA, Guid userB, CancellationToken cancellationToken);

    /// <summary>
    /// Evaluates friendship and two-way block state for one viewer and distinct targets in request order from a
    /// single read-consistent snapshot.
    /// </summary>
    Task<IReadOnlyList<RelationshipAuthorizationItem>> EvaluateRelationshipsAsync(
        Guid viewerId, IReadOnlyCollection<Guid> targetIds, CancellationToken cancellationToken);

    void AddFriendRequest(FriendRequest request);

    void UpdateFriendRequest(FriendRequest request);

    void AddFriendship(Friendship friendship);

    void RemoveFriendship(Friendship friendship);

    void AddBlock(UserBlock block);

    void RemoveBlock(UserBlock block);

    void AddOutboxEvent(GraphOutboxEvent graphEvent);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Local database transaction holding the PostgreSQL advisory lock for one unordered account pair.
/// Pair-scoped commands serialize on it so concurrent request/accept/block operations observe each other.
/// </summary>
public interface IGraphTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}
