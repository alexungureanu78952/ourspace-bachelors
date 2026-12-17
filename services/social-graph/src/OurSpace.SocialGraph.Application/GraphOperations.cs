using OurSpace.SocialGraph.Domain;

namespace OurSpace.SocialGraph.Application;

/// <summary>
/// Application use cases for the private social graph. Every operation authorizes the caller through Identity,
/// validates target availability where relevant, and writes state plus outbox events in one local transaction.
/// </summary>
public sealed class GraphOperations(
    IGraphStore store, ICurrentUser currentUser, IIdentityAccountClient accounts, TimeProvider clock)
{
    private readonly GraphAccess access = new(currentUser, accounts);

    public async Task<SendFriendRequestResponse> SendFriendRequestAsync(
        Guid addresseeId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        if (addresseeId == Guid.Empty) throw new GraphValidationException("Addressee ID is required.");
        if (addresseeId == userId) throw new GraphValidationException("You cannot send a friend request to yourself.");
        await access.RequireActiveTargetAsync(addresseeId, cancellationToken);
        await using var transaction = await store.BeginPairTransactionAsync(userId, addresseeId, cancellationToken);
        if (await store.IsBlockedEitherWayAsync(userId, addresseeId, cancellationToken))
            throw new GraphForbiddenException("Interaction with this account is blocked.");
        if (await store.FindFriendshipAsync(userId, addresseeId, cancellationToken) is not null)
            throw new GraphConflictException("You are already friends.");

        var now = clock.GetUtcNow();
        var pending = await store.FindPendingRequestBetweenAsync(userId, addresseeId, cancellationToken);
        if (pending is not null)
        {
            if (pending.RequesterId == userId)
                return new SendFriendRequestResponse(pending.Id, StatusName(pending.Status), null);
            pending.Accept(now);
            store.UpdateFriendRequest(pending);
            var friendship = Friendship.Create(Guid.NewGuid(), userId, addresseeId, now);
            store.AddFriendship(friendship);
            store.AddOutboxEvent(SocialGraphEvents.Create(
                SocialGraphEventTypes.FriendshipEstablished, friendship.Id, 1, now,
                new
                {
                    friendshipId = friendship.Id,
                    requesterId = pending.RequesterId,
                    addresseeId = pending.AddresseeId,
                    requestId = pending.Id,
                    acceptedBy = userId,
                }));
            await store.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new SendFriendRequestResponse(pending.Id, "accepted", friendship.Id);
        }

        var request = FriendRequest.Create(Guid.NewGuid(), userId, addresseeId, now);
        store.AddFriendRequest(request);
        store.AddOutboxEvent(SocialGraphEvents.Create(
            SocialGraphEventTypes.FriendRequestCreated, request.Id, 1, now,
            new { requestId = request.Id, requesterId = request.RequesterId, addresseeId = request.AddresseeId }));
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new SendFriendRequestResponse(request.Id, "pending", null);
    }

    public async Task<AcceptFriendRequestResponse> AcceptRequestAsync(
        Guid requestId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var initial = await store.FindRequestAsync(requestId, cancellationToken);
        if (initial is null || initial.AddresseeId != userId)
            throw new GraphNotFoundException("Friend request not found.");
        await using var transaction = await store.BeginPairTransactionAsync(
            initial.RequesterId, initial.AddresseeId, cancellationToken);
        var request = await store.FindRequestAsync(requestId, cancellationToken);
        if (request is null || request.AddresseeId != userId)
            throw new GraphNotFoundException("Friend request not found.");
        if (request.Status != FriendRequestStatus.Pending)
            throw new GraphConflictException("The friend request is no longer pending.");
        if (await store.IsBlockedEitherWayAsync(request.RequesterId, request.AddresseeId, cancellationToken))
            throw new GraphForbiddenException("Interaction with this account is blocked.");
        var now = clock.GetUtcNow();
        if (await store.FindFriendshipAsync(request.RequesterId, request.AddresseeId, cancellationToken) is not null)
            throw new GraphConflictException("You are already friends.");
        request.Accept(now);
        store.UpdateFriendRequest(request);
        var friendship = Friendship.Create(Guid.NewGuid(), request.RequesterId, request.AddresseeId, now);
        store.AddFriendship(friendship);
        store.AddOutboxEvent(SocialGraphEvents.Create(
            SocialGraphEventTypes.FriendshipEstablished, friendship.Id, 1, now,
            new
            {
                friendshipId = friendship.Id,
                requesterId = request.RequesterId,
                addresseeId = request.AddresseeId,
                requestId = request.Id,
                acceptedBy = userId,
            }));
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AcceptFriendRequestResponse(
            request.Id, friendship.Id, request.RequesterId, friendship.CreatedAt);
    }

    public async Task<FriendRequestResponse> DeclineRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var initial = await store.FindRequestAsync(requestId, cancellationToken);
        if (initial is null || initial.AddresseeId != userId)
            throw new GraphNotFoundException("Friend request not found.");
        await using var transaction = await store.BeginPairTransactionAsync(
            initial.RequesterId, initial.AddresseeId, cancellationToken);
        var request = await store.FindRequestAsync(requestId, cancellationToken);
        if (request is null || request.AddresseeId != userId)
            throw new GraphNotFoundException("Friend request not found.");
        var now = clock.GetUtcNow();
        request.Decline(now);
        store.UpdateFriendRequest(request);
        store.AddOutboxEvent(SocialGraphEvents.Create(
            SocialGraphEventTypes.FriendRequestDeclined, request.Id, 2, now,
            new { requestId = request.Id, requesterId = request.RequesterId, addresseeId = request.AddresseeId }));
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(request);
    }

    public async Task<FriendRequestResponse> CancelRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var initial = await store.FindRequestAsync(requestId, cancellationToken);
        if (initial is null || initial.RequesterId != userId)
            throw new GraphNotFoundException("Friend request not found.");
        await using var transaction = await store.BeginPairTransactionAsync(
            initial.RequesterId, initial.AddresseeId, cancellationToken);
        var request = await store.FindRequestAsync(requestId, cancellationToken);
        if (request is null || request.RequesterId != userId)
            throw new GraphNotFoundException("Friend request not found.");
        var now = clock.GetUtcNow();
        request.Cancel(now);
        store.UpdateFriendRequest(request);
        store.AddOutboxEvent(SocialGraphEvents.Create(
            SocialGraphEventTypes.FriendRequestCancelled, request.Id, 2, now,
            new { requestId = request.Id, requesterId = request.RequesterId, addresseeId = request.AddresseeId }));
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(request);
    }

    public async Task RemoveFriendAsync(Guid friendId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        if (friendId == Guid.Empty) throw new GraphValidationException("Friend ID is required.");
        await using var transaction = await store.BeginPairTransactionAsync(userId, friendId, cancellationToken);
        var friendship = await store.FindFriendshipAsync(userId, friendId, cancellationToken);
        if (friendship is null) return;
        store.RemoveFriendship(friendship);
        store.AddOutboxEvent(SocialGraphEvents.Create(
            SocialGraphEventTypes.FriendshipRemoved, friendship.Id, 2, clock.GetUtcNow(),
            new { friendshipId = friendship.Id, userId, friendId }));
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<BlockResponse> BlockUserAsync(Guid blockedId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        if (blockedId == Guid.Empty) throw new GraphValidationException("Blocked account ID is required.");
        if (blockedId == userId) throw new GraphValidationException("You cannot block yourself.");
        await access.RequireExistingTargetAsync(blockedId, cancellationToken);
        await using var transaction = await store.BeginPairTransactionAsync(userId, blockedId, cancellationToken);
        var existing = await store.FindBlockAsync(userId, blockedId, cancellationToken);
        if (existing is not null) return new BlockResponse(existing.Id, existing.BlockedId, existing.CreatedAt);

        var now = clock.GetUtcNow();
        var block = UserBlock.Create(Guid.NewGuid(), userId, blockedId, now);
        store.AddBlock(block);
        var friendship = await store.FindFriendshipAsync(userId, blockedId, cancellationToken);
        if (friendship is not null)
        {
            store.RemoveFriendship(friendship);
            store.AddOutboxEvent(SocialGraphEvents.Create(
                SocialGraphEventTypes.FriendshipRemoved, friendship.Id, 2, now,
                new { friendshipId = friendship.Id, userId, friendId = blockedId }));
        }

        foreach (var pending in await store.FindPendingRequestsBetweenAsync(userId, blockedId, cancellationToken))
        {
            if (!pending.CancelForBlock(now)) continue;
            store.UpdateFriendRequest(pending);
            store.AddOutboxEvent(SocialGraphEvents.Create(
                SocialGraphEventTypes.FriendRequestCancelled, pending.Id, 2, now,
                new
                {
                    requestId = pending.Id,
                    requesterId = pending.RequesterId,
                    addresseeId = pending.AddresseeId,
                    reason = "blocked",
                }));
        }

        store.AddOutboxEvent(SocialGraphEvents.Create(
            SocialGraphEventTypes.UserBlocked, block.Id, 1, now,
            new { blockId = block.Id, blockerId = block.BlockerId, blockedId = block.BlockedId }));
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new BlockResponse(block.Id, block.BlockedId, block.CreatedAt);
    }

    public async Task UnblockUserAsync(Guid blockedId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        if (blockedId == Guid.Empty) throw new GraphValidationException("Blocked account ID is required.");
        await using var transaction = await store.BeginPairTransactionAsync(userId, blockedId, cancellationToken);
        var block = await store.FindBlockAsync(userId, blockedId, cancellationToken);
        if (block is null) return;
        store.RemoveBlock(block);
        store.AddOutboxEvent(SocialGraphEvents.Create(
            SocialGraphEventTypes.UserUnblocked, block.Id, 2, clock.GetUtcNow(),
            new { blockId = block.Id, blockerId = block.BlockerId, blockedId = block.BlockedId }));
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FriendRequestResponse>> ListIncomingRequestsAsync(
        CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        return (await store.ListIncomingRequestsAsync(userId, cancellationToken)).Select(ToResponse).ToList();
    }

    public async Task<IReadOnlyList<FriendRequestResponse>> ListOutgoingRequestsAsync(
        CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        return (await store.ListOutgoingRequestsAsync(userId, cancellationToken)).Select(ToResponse).ToList();
    }

    public async Task<IReadOnlyList<FriendResponse>> ListFriendsAsync(CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        return (await store.ListFriendshipsAsync(userId, cancellationToken))
            .Select(friendship => new FriendResponse(friendship.Id, friendship.FriendId(userId), friendship.CreatedAt))
            .ToList();
    }

    public async Task<IReadOnlyList<BlockResponse>> ListBlocksAsync(CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        return (await store.ListBlocksAsync(userId, cancellationToken))
            .Select(block => new BlockResponse(block.Id, block.BlockedId, block.CreatedAt))
            .ToList();
    }

    public async Task<RelationshipResponse> GetRelationshipAsync(Guid otherId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        if (otherId == Guid.Empty) throw new GraphValidationException("Account ID is required.");
        var isFriend = await store.FindFriendshipAsync(userId, otherId, cancellationToken) is not null;
        var pending = await store.FindPendingRequestBetweenAsync(userId, otherId, cancellationToken);
        var blockedByMe = await store.FindBlockAsync(userId, otherId, cancellationToken) is not null;
        return new RelationshipResponse(
            otherId,
            isFriend,
            pending?.AddresseeId == userId,
            pending?.RequesterId == userId,
            blockedByMe);
    }

    private static FriendRequestResponse ToResponse(FriendRequest request) => new(
        request.Id, request.RequesterId, request.AddresseeId, StatusName(request.Status),
        request.CreatedAt, request.RespondedAt);

    private static string StatusName(FriendRequestStatus status) => status switch
    {
        FriendRequestStatus.Pending => "pending",
        FriendRequestStatus.Accepted => "accepted",
        FriendRequestStatus.Declined => "declined",
        FriendRequestStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
}
