using OurSpace.SocialGraph.Domain;
using Xunit;

namespace OurSpace.SocialGraph.UnitTests;

public sealed class SocialGraphDomainTests
{
    [Fact]
    public void FriendRequestValidatesParticipantsAndCanonicalizesPair()
    {
        var userA = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var userB = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var now = DateTimeOffset.UtcNow;
        var request = FriendRequest.Create(Guid.NewGuid(), userA, userB, now);
        Assert.Equal(FriendRequestStatus.Pending, request.Status);
        Assert.Equal(userB, request.UserLowId);
        Assert.Equal(userA, request.UserHighId);
        Assert.Throws<GraphValidationException>(() => FriendRequest.Create(Guid.NewGuid(), userA, userA, now));
        Assert.Throws<GraphValidationException>(() => FriendRequest.Create(Guid.Empty, userA, userB, now));
        Assert.Throws<GraphValidationException>(() => FriendRequest.Create(Guid.NewGuid(), Guid.Empty, userB, now));
    }

    [Fact]
    public void FriendRequestTransitionsAreOneWayAndBlockCancelsPending()
    {
        var now = DateTimeOffset.UtcNow;
        var request = FriendRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now);
        request.Accept(now.AddSeconds(1));
        Assert.Equal(FriendRequestStatus.Accepted, request.Status);
        Assert.Equal(now.AddSeconds(1), request.RespondedAt);
        Assert.Throws<GraphConflictException>(() => request.Decline(now));
        Assert.Throws<GraphConflictException>(() => request.Cancel(now));
        Assert.False(request.CancelForBlock(now));

        var pending = FriendRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now);
        Assert.True(pending.CancelForBlock(now));
        Assert.Equal(FriendRequestStatus.Cancelled, pending.Status);
        Assert.False(pending.CancelForBlock(now.AddSeconds(2)));
    }

    [Fact]
    public void FriendshipAndBlockRejectSelfAndCanonicalizeFriendship()
    {
        var userA = Guid.Parse("00000000-0000-0000-0000-0000000000aa");
        var userB = Guid.Parse("00000000-0000-0000-0000-0000000000bb");
        var now = DateTimeOffset.UtcNow;
        var friendship = Friendship.Create(Guid.NewGuid(), userA, userB, now);
        Assert.Equal(userA, friendship.UserLowId);
        Assert.Equal(userB, friendship.UserHighId);
        Assert.Equal(userB, friendship.FriendId(userA));
        Assert.Equal(userA, friendship.FriendId(userB));
        Assert.Throws<GraphForbiddenException>(() => friendship.FriendId(Guid.NewGuid()));
        Assert.Throws<GraphValidationException>(() => Friendship.Create(Guid.NewGuid(), userA, userA, now));

        var block = UserBlock.Create(Guid.NewGuid(), userA, userB, now);
        Assert.Equal(userA, block.BlockerId);
        Assert.Equal(userB, block.BlockedId);
        Assert.Throws<GraphValidationException>(() => UserBlock.Create(Guid.NewGuid(), userA, userA, now));
    }

    [Fact]
    public void SameReversedStateIsRejectedByEntities()
    {
        var user = Guid.NewGuid();
        Assert.Throws<GraphValidationException>(() => FriendRequest.Create(Guid.NewGuid(), user, user, DateTimeOffset.UtcNow));
        Assert.Throws<GraphValidationException>(() => Friendship.Create(Guid.NewGuid(), user, user, DateTimeOffset.UtcNow));
        Assert.Throws<GraphValidationException>(() => UserBlock.Create(Guid.NewGuid(), user, user, DateTimeOffset.UtcNow));
    }
}
