using System.Data;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using OurSpace.SocialGraph.Application;
using OurSpace.SocialGraph.Domain;

namespace OurSpace.SocialGraph.Infrastructure;

public sealed class EfGraphStore(SocialGraphDbContext database) : IGraphStore
{
    public async Task<IReadOnlyList<FriendRequest>> ListIncomingRequestsAsync(
        Guid addresseeId, CancellationToken cancellationToken) =>
        await database.FriendRequests.AsNoTracking()
            .Where(request => request.AddresseeId == addresseeId && request.Status == FriendRequestStatus.Pending)
            .OrderByDescending(request => request.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FriendRequest>> ListOutgoingRequestsAsync(
        Guid requesterId, CancellationToken cancellationToken) =>
        await database.FriendRequests.AsNoTracking()
            .Where(request => request.RequesterId == requesterId && request.Status == FriendRequestStatus.Pending)
            .OrderByDescending(request => request.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Friendship>> ListFriendshipsAsync(
        Guid userId, CancellationToken cancellationToken) =>
        await database.Friendships.AsNoTracking()
            .Where(friendship => friendship.UserLowId == userId || friendship.UserHighId == userId)
            .OrderByDescending(friendship => friendship.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UserBlock>> ListBlocksAsync(
        Guid blockerId, CancellationToken cancellationToken) =>
        await database.UserBlocks.AsNoTracking()
            .Where(block => block.BlockerId == blockerId)
            .OrderByDescending(block => block.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<FriendRequest?> FindRequestAsync(Guid requestId, CancellationToken cancellationToken) =>
        database.FriendRequests.AsNoTracking()
            .SingleOrDefaultAsync(request => request.Id == requestId, cancellationToken);

    public async Task<IReadOnlyList<Friendship>> FindFriendshipsWithAsync(
        Guid userId, IReadOnlyCollection<Guid> otherIds, CancellationToken cancellationToken)
    {
        var ids = otherIds.ToArray();
        if (ids.Length == 0) return [];
        return await database.Friendships.AsNoTracking()
            .Where(friendship =>
                (friendship.UserLowId == userId && ids.Contains(friendship.UserHighId)) ||
                (friendship.UserHighId == userId && ids.Contains(friendship.UserLowId)))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FriendRequest>> FindPendingRequestsWithAsync(
        Guid userId, IReadOnlyCollection<Guid> otherIds, CancellationToken cancellationToken)
    {
        var ids = otherIds.ToArray();
        if (ids.Length == 0) return [];
        return await database.FriendRequests.AsNoTracking()
            .Where(request => request.Status == FriendRequestStatus.Pending &&
                ((request.UserLowId == userId && ids.Contains(request.UserHighId)) ||
                    (request.UserHighId == userId && ids.Contains(request.UserLowId))))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UserBlock>> FindBlocksByAsync(
        Guid blockerId, IReadOnlyCollection<Guid> blockedIds, CancellationToken cancellationToken)
    {
        var ids = blockedIds.ToArray();
        if (ids.Length == 0) return [];
        return await database.UserBlocks.AsNoTracking()
            .Where(block => block.BlockerId == blockerId && ids.Contains(block.BlockedId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RelationshipAuthorizationItem>> EvaluateRelationshipsAsync(
        Guid viewerId, IReadOnlyCollection<Guid> targetIds, CancellationToken cancellationToken)
    {
        var ids = targetIds.ToArray();
        if (ids.Length == 0) return [];
        await using var transaction = await database.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);
        var friendships = await database.Friendships.AsNoTracking()
            .Where(friendship =>
                (friendship.UserLowId == viewerId && ids.Contains(friendship.UserHighId)) ||
                (friendship.UserHighId == viewerId && ids.Contains(friendship.UserLowId)))
            .ToListAsync(cancellationToken);
        var blocks = await database.UserBlocks.AsNoTracking()
            .Where(block =>
                (block.BlockerId == viewerId && ids.Contains(block.BlockedId)) ||
                (block.BlockedId == viewerId && ids.Contains(block.BlockerId)))
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var friendIds = friendships.Select(friendship => friendship.FriendId(viewerId)).ToHashSet();
        var blockedIds = blocks
            .Select(block => block.BlockerId == viewerId ? block.BlockedId : block.BlockerId)
            .ToHashSet();
        return ids.Select(targetId =>
        {
            if (targetId == viewerId) return new RelationshipAuthorizationItem(targetId, false, false, false);
            var isFriend = friendIds.Contains(targetId);
            var blockedEitherWay = blockedIds.Contains(targetId);
            return new RelationshipAuthorizationItem(
                targetId, isFriend, blockedEitherWay, isFriend && !blockedEitherWay);
        }).ToList();
    }

    public async Task<IGraphTransaction> BeginPairTransactionAsync(
        Guid userA, Guid userB, CancellationToken cancellationToken)
    {
        var (low, high) = GraphPair.Canonical(userA, userB);
        var lowBytes = low.ToByteArray();
        var highBytes = high.ToByteArray();
        var pair = new byte[lowBytes.Length + highBytes.Length];
        lowBytes.CopyTo(pair, 0);
        highBytes.CopyTo(pair, lowBytes.Length);
        var lockKey = BitConverter.ToInt64(SHA256.HashData(pair), 0);
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await database.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({lockKey})", cancellationToken);
            return new EfGraphTransaction(transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public Task<FriendRequest?> FindPendingRequestBetweenAsync(
        Guid userA, Guid userB, CancellationToken cancellationToken)
    {
        var (low, high) = GraphPair.Canonical(userA, userB);
        return database.FriendRequests.SingleOrDefaultAsync(
            request => request.UserLowId == low && request.UserHighId == high &&
                request.Status == FriendRequestStatus.Pending, cancellationToken);
    }

    public async Task<IReadOnlyList<FriendRequest>> FindPendingRequestsBetweenAsync(
        Guid userA, Guid userB, CancellationToken cancellationToken)
    {
        var (low, high) = GraphPair.Canonical(userA, userB);
        return await database.FriendRequests
            .Where(request => request.UserLowId == low && request.UserHighId == high &&
                request.Status == FriendRequestStatus.Pending)
            .ToListAsync(cancellationToken);
    }

    public Task<Friendship?> FindFriendshipAsync(Guid userA, Guid userB, CancellationToken cancellationToken)
    {
        var (low, high) = GraphPair.Canonical(userA, userB);
        return database.Friendships.SingleOrDefaultAsync(
            friendship => friendship.UserLowId == low && friendship.UserHighId == high, cancellationToken);
    }

    public Task<UserBlock?> FindBlockAsync(Guid blockerId, Guid blockedId, CancellationToken cancellationToken) =>
        database.UserBlocks.SingleOrDefaultAsync(
            block => block.BlockerId == blockerId && block.BlockedId == blockedId, cancellationToken);

    public Task<bool> IsBlockedEitherWayAsync(Guid userA, Guid userB, CancellationToken cancellationToken) =>
        database.UserBlocks.AnyAsync(
            block => (block.BlockerId == userA && block.BlockedId == userB) ||
                (block.BlockerId == userB && block.BlockedId == userA), cancellationToken);

    public void AddFriendRequest(FriendRequest request) => database.FriendRequests.Add(request);

    public void UpdateFriendRequest(FriendRequest request) => database.FriendRequests.Update(request);

    public void AddFriendship(Friendship friendship) => database.Friendships.Add(friendship);

    public void RemoveFriendship(Friendship friendship) => database.Friendships.Remove(friendship);

    public void AddBlock(UserBlock block) => database.UserBlocks.Add(block);

    public void RemoveBlock(UserBlock block) => database.UserBlocks.Remove(block);

    public void AddOutboxEvent(GraphOutboxEvent graphEvent) =>
        database.OutboxMessages.Add(new GraphOutboxMessage
        {
            EventId = graphEvent.EventId,
            EventType = graphEvent.EventType,
            SchemaVersion = SocialGraphEventTypes.SchemaVersion,
            Producer = SocialGraphEventTypes.Producer,
            AggregateId = graphEvent.AggregateId,
            AggregateVersion = graphEvent.AggregateVersion,
            OccurredAt = graphEvent.OccurredAt,
            CorrelationId = graphEvent.CorrelationId,
            CausationId = graphEvent.CausationId,
            Payload = graphEvent.PayloadJson,
        });

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation } postgres)
        {
            throw new GraphConflictException(postgres.ConstraintName switch
            {
                "IX_Friendships_Pair" => "You are already friends.",
                "IX_FriendRequests_PendingPair" => "A friend request is already pending.",
                "IX_UserBlocks_Pair" => "You have already blocked this account.",
                _ => "The relationship changed concurrently.",
            });
        }
    }

    private sealed class EfGraphTransaction(IDbContextTransaction transaction) : IGraphTransaction
    {
        private bool completed;

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            await transaction.CommitAsync(cancellationToken);
            completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (!completed) await transaction.RollbackAsync(CancellationToken.None);
            await transaction.DisposeAsync();
        }
    }
}
