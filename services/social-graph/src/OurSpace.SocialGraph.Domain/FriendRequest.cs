namespace OurSpace.SocialGraph.Domain;

public enum FriendRequestStatus
{
    Pending,
    Accepted,
    Declined,
    Cancelled,
}

public sealed class FriendRequest
{
    public Guid Id { get; set; }
    public Guid RequesterId { get; set; }
    public Guid AddresseeId { get; set; }
    public Guid UserLowId { get; set; }
    public Guid UserHighId { get; set; }
    public FriendRequestStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }

    public bool Involves(Guid userId) => RequesterId == userId || AddresseeId == userId;

    public static FriendRequest Create(Guid id, Guid requesterId, Guid addresseeId, DateTimeOffset now)
    {
        if (id == Guid.Empty) throw new GraphValidationException("Friend request ID is required.");
        if (requesterId == Guid.Empty || addresseeId == Guid.Empty)
            throw new GraphValidationException("Both account IDs are required.");
        if (requesterId == addresseeId)
            throw new GraphValidationException("You cannot send a friend request to yourself.");
        var (low, high) = GraphPair.Canonical(requesterId, addresseeId);
        return new FriendRequest
        {
            Id = id,
            RequesterId = requesterId,
            AddresseeId = addresseeId,
            UserLowId = low,
            UserHighId = high,
            Status = FriendRequestStatus.Pending,
            CreatedAt = now,
        };
    }

    public void Accept(DateTimeOffset now) => Transition(FriendRequestStatus.Accepted, now);

    public void Decline(DateTimeOffset now) => Transition(FriendRequestStatus.Declined, now);

    public void Cancel(DateTimeOffset now) => Transition(FriendRequestStatus.Cancelled, now);

    /// <summary>Blocking cancels a pending request without turning it into a decision by the addressee.</summary>
    public bool CancelForBlock(DateTimeOffset now)
    {
        if (Status != FriendRequestStatus.Pending) return false;
        Status = FriendRequestStatus.Cancelled;
        RespondedAt = now;
        return true;
    }

    private void Transition(FriendRequestStatus target, DateTimeOffset now)
    {
        if (Status != FriendRequestStatus.Pending)
            throw new GraphConflictException("The friend request is no longer pending.");
        Status = target;
        RespondedAt = now;
    }
}

public sealed class Friendship
{
    public Guid Id { get; set; }
    public Guid UserLowId { get; set; }
    public Guid UserHighId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public bool Involves(Guid userId) => UserLowId == userId || UserHighId == userId;

    public Guid FriendId(Guid userId)
    {
        if (userId == UserLowId) return UserHighId;
        if (userId == UserHighId) return UserLowId;
        throw new GraphForbiddenException("The friendship does not include this account.");
    }

    public static Friendship Create(Guid id, Guid userA, Guid userB, DateTimeOffset now)
    {
        if (id == Guid.Empty) throw new GraphValidationException("Friendship ID is required.");
        if (userA == Guid.Empty || userB == Guid.Empty)
            throw new GraphValidationException("Both account IDs are required.");
        if (userA == userB)
            throw new GraphValidationException("You cannot befriend yourself.");
        var (low, high) = GraphPair.Canonical(userA, userB);
        return new Friendship { Id = id, UserLowId = low, UserHighId = high, CreatedAt = now };
    }
}

public sealed class UserBlock
{
    public Guid Id { get; set; }
    public Guid BlockerId { get; set; }
    public Guid BlockedId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public static UserBlock Create(Guid id, Guid blockerId, Guid blockedId, DateTimeOffset now)
    {
        if (id == Guid.Empty) throw new GraphValidationException("Block ID is required.");
        if (blockerId == Guid.Empty || blockedId == Guid.Empty)
            throw new GraphValidationException("Both account IDs are required.");
        if (blockerId == blockedId)
            throw new GraphValidationException("You cannot block yourself.");
        return new UserBlock { Id = id, BlockerId = blockerId, BlockedId = blockedId, CreatedAt = now };
    }
}

public static class GraphPair
{
    public static (Guid Low, Guid High) Canonical(Guid userA, Guid userB) =>
        userA.CompareTo(userB) <= 0 ? (userA, userB) : (userB, userA);
}
