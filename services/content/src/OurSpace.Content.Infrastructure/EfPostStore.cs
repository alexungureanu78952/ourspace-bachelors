using Microsoft.EntityFrameworkCore;
using Npgsql;
using OurSpace.Content.Application;
using OurSpace.Content.Domain;

namespace OurSpace.Content.Infrastructure;

public sealed class EfPostStore(ContentDbContext database) : IPostStore
{
    public Task<Post?> FindPostAsync(Guid postId, CancellationToken cancellationToken) =>
        database.Posts.SingleOrDefaultAsync(post => post.Id == postId, cancellationToken);

    public async Task<IReadOnlyList<Post>> FindPostsAsync(
        IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken)
    {
        var ids = postIds.ToArray();
        if (ids.Length == 0) return [];
        return await database.Posts.AsNoTracking()
            .Where(post => ids.Contains(post.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Post>> ListByAuthorAsync(
        Guid authorId, IReadOnlyCollection<PostStatus> statuses, IReadOnlyCollection<PostAudience>? audiences,
        PostCursor? cursor, int take, CancellationToken cancellationToken)
    {
        var statusList = statuses.ToArray();
        var query = database.Posts.AsNoTracking()
            .Where(post => post.AuthorId == authorId && statusList.Contains(post.Status));
        if (audiences is not null)
        {
            var audienceList = audiences.ToArray();
            query = query.Where(post => audienceList.Contains(post.Audience));
        }

        if (cursor is not null)
        {
            query = query.Where(post =>
                post.CreatedAt < cursor.CreatedAt ||
                (post.CreatedAt == cursor.CreatedAt && post.Id.CompareTo(cursor.Id) < 0));
        }

        return await query
            .OrderByDescending(post => post.CreatedAt)
            .ThenByDescending(post => post.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MediaAsset>> FindMediaForAttachmentAsync(
        IReadOnlyCollection<Guid> mediaIds, CancellationToken cancellationToken)
    {
        var ids = mediaIds.ToArray();
        if (ids.Length == 0) return [];
        return await database.MediaAssets.Include(media => media.Variants)
            .Where(media => ids.Contains(media.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MediaAsset>> FindAttachedMediaAsync(
        Guid postId, CancellationToken cancellationToken) =>
        await database.MediaAssets
            .Where(media => database.PostMedia.Any(attachment =>
                attachment.PostId == postId && attachment.MediaId == media.Id))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PostAttachmentData>> ListAttachmentsAsync(
        IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken)
    {
        var ids = postIds.ToArray();
        if (ids.Length == 0) return [];
        var attachments = await database.PostMedia.AsNoTracking()
            .Where(attachment => ids.Contains(attachment.PostId))
            .OrderBy(attachment => attachment.PostId)
            .ThenBy(attachment => attachment.Position)
            .ToListAsync(cancellationToken);
        if (attachments.Count == 0) return [];
        var mediaIds = attachments.Select(attachment => attachment.MediaId).Distinct().ToArray();
        var mediaById = await database.MediaAssets.AsNoTracking().Include(media => media.Variants)
            .Where(media => mediaIds.Contains(media.Id))
            .ToDictionaryAsync(media => media.Id, cancellationToken);
        var results = new List<PostAttachmentData>(attachments.Count);
        foreach (var attachment in attachments)
        {
            if (!mediaById.TryGetValue(attachment.MediaId, out var media)) continue;
            results.Add(new PostAttachmentData(
                attachment.PostId,
                attachment.Position,
                media.Id,
                MediaPolicy.KindName(media.Kind),
                attachment.Alt,
                media.Width,
                media.Height,
                media.DurationMs,
                PostResponseMapping.ToVariantSummaries(media.Variants)));
        }

        return results;
    }

    public void StagePostAttachment(Guid postId, Guid mediaId, int position, string? alt) =>
        database.PostMedia.Add(new PostMedia
        {
            PostId = postId,
            MediaId = mediaId,
            Position = position,
            Alt = alt,
        });

    public async Task<StoredIdempotencyRecord?> FindIdempotencyAsync(
        Guid authorId, string key, CancellationToken cancellationToken) =>
        await database.PostIdempotencyRecords.AsNoTracking()
            .Where(record => record.AuthorId == authorId && record.Key == key)
            .Select(record => new StoredIdempotencyRecord(
                record.AuthorId, record.Key, record.RequestHash, record.ResponseJson, record.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task RemoveIdempotencyAsync(Guid authorId, string key, CancellationToken cancellationToken) =>
        await database.PostIdempotencyRecords
            .Where(record => record.AuthorId == authorId && record.Key == key)
            .ExecuteDeleteAsync(cancellationToken);

    public void StagePost(Post post) => database.Posts.Add(post);

    public void StageOutbox(ContentOutboxEvent contentEvent) =>
        database.OutboxMessages.Add(new ContentOutboxMessage
        {
            EventId = contentEvent.EventId,
            EventType = contentEvent.EventType,
            SchemaVersion = ContentEventTypes.SchemaVersion,
            Producer = ContentEventTypes.Producer,
            AggregateId = contentEvent.AggregateId,
            AggregateVersion = contentEvent.AggregateVersion,
            OccurredAt = contentEvent.OccurredAt,
            CorrelationId = contentEvent.CorrelationId,
            CausationId = contentEvent.CausationId,
            Payload = contentEvent.PayloadJson,
        });

    public void StageIdempotency(StoredIdempotencyRecord record) =>
        database.PostIdempotencyRecords.Add(new PostIdempotencyRecord
        {
            AuthorId = record.AuthorId,
            Key = record.Key,
            RequestHash = record.RequestHash,
            ResponseJson = record.ResponseJson,
            CreatedAt = record.CreatedAt,
        });

    public void ClearTracking() => database.ChangeTracker.Clear();

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_PostIdempotencyRecords" })
        {
            throw new PostIdempotencyRaceException();
        }
    }
}
