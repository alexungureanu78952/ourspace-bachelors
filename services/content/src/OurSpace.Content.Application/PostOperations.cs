using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OurSpace.Content.Domain;

namespace OurSpace.Content.Application;

public sealed class PostOperations(
    IPostStore store, ICurrentUser currentUser, IIdentityAccountClient identity, ISocialGraphClient socialGraph,
    TimeProvider clock)
{
    public const int MaxAuthorizedBatchSize = 100;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;
    public static readonly TimeSpan IdempotencyRetention = TimeSpan.FromHours(24);
    private readonly ContentAccess access = new(currentUser, identity);

    public async Task<CreatePostResult> CreatePostAsync(
        string? title, string? body, string? audience, IReadOnlyList<PostAttachmentInput> attachments,
        string? idempotencyKey, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var key = ValidateIdempotencyKey(idempotencyKey);
        if (!PostRules.TryParseAudience(audience, out var parsedAudience))
            throw new PostValidationException("Audience must be public, friends or private.");
        var normalizedAttachments = ValidateAttachments(attachments);
        var normalizedTitle = PostRules.NormalizeTitle(title);
        var normalizedBody = PostRules.NormalizeBody(body);
        var now = clock.GetUtcNow();
        var fingerprint = RequestFingerprint(normalizedTitle, normalizedBody, parsedAudience, normalizedAttachments);

        var existing = await store.FindIdempotencyAsync(userId, key, cancellationToken);
        if (existing is not null)
        {
            if (now - existing.CreatedAt < IdempotencyRetention)
            {
                if (!string.Equals(existing.RequestHash, fingerprint, StringComparison.Ordinal))
                    throw new PostIdempotencyConflictException(
                        "This Idempotency-Key was already used with a different request.");
                return new CreatePostResult(DeserializeResponse(existing.ResponseJson), true);
            }

            await store.RemoveIdempotencyAsync(userId, key, cancellationToken);
        }

        IReadOnlyList<MediaAsset> media = normalizedAttachments.Count == 0
            ? []
            : await store.FindMediaForAttachmentAsync(
                normalizedAttachments.Select(item => item.MediaId).ToArray(), cancellationToken);
        var mediaById = media.ToDictionary(item => item.Id);
        foreach (var attachment in normalizedAttachments)
        {
            if (!mediaById.TryGetValue(attachment.MediaId, out var asset) || asset.OwnerId != userId ||
                asset.Status != MediaStatus.Ready || asset.AttachedPostId is not null || asset.PurgedAt is not null)
            {
                throw new PostValidationException(
                    "Each attachment must be a ready, unattached media upload owned by the author.");
            }
        }

        if (media.Count(item => item.Kind == MediaKind.Audio) > 1 || media.Count(item => item.Kind == MediaKind.Video) > 1)
            throw new PostValidationException("A post can include at most one audio and one video attachment.");

        var post = Post.Create(Guid.NewGuid(), userId, normalizedTitle, normalizedBody, parsedAudience, now);
        var responseAttachments = normalizedAttachments
            .Select(attachment => ToAttachmentSummary(mediaById[attachment.MediaId], attachment.Alt))
            .ToList();
        var response = PostResponseMapping.ToResponse(post, responseAttachments);
        store.StagePost(post);
        for (var index = 0; index < normalizedAttachments.Count; index++)
        {
            var attachment = normalizedAttachments[index];
            var asset = mediaById[attachment.MediaId];
            asset.Attach(post.Id, now);
            store.StagePostAttachment(post.Id, asset.Id, index, attachment.Alt);
        }

        store.StageOutbox(ContentEvents.Create(
            ContentEventTypes.PostCreated, post.Id, post.Version, now,
            new { postId = post.Id, authorId = post.AuthorId, audience = PostRules.AudienceName(post.Audience) }));
        store.StageIdempotency(new StoredIdempotencyRecord(
            userId, key, fingerprint, JsonSerializer.Serialize(response, ContentJson.Options), now));
        try
        {
            await store.SaveChangesAsync(cancellationToken);
        }
        catch (PostIdempotencyRaceException)
        {
            store.ClearTracking();
            var raced = await store.FindIdempotencyAsync(userId, key, cancellationToken);
            if (raced is null || !string.Equals(raced.RequestHash, fingerprint, StringComparison.Ordinal))
                throw new PostIdempotencyConflictException(
                    "This Idempotency-Key was already used with a different request.");
            return new CreatePostResult(DeserializeResponse(raced.ResponseJson), true);
        }

        return new CreatePostResult(response, false);
    }

    public async Task<PostResponse> GetPostAsync(Guid postId, CancellationToken cancellationToken)
    {
        var viewerId = await access.RequireUserAsync(cancellationToken);
        var post = await store.FindPostAsync(postId, cancellationToken);
        if (post is null || post.Status != PostStatus.Active) throw new PostNotFoundException("Post not found.");
        if (post.AuthorId != viewerId)
        {
            var author = await identity.GetStatusAsync(post.AuthorId, cancellationToken);
            if (author.Outcome == AccountStatusOutcome.Unavailable)
                throw new ContentDependencyUnavailableException("Account status could not be verified.");
            if (author.Account is not { Eligible: true }) throw new PostNotFoundException("Post not found.");
            var relations = await socialGraph.EvaluateAsync(viewerId, [post.AuthorId], cancellationToken);
            var relation = relations.FirstOrDefault(item => item.TargetId == post.AuthorId);
            if (!IsVisible(post, viewerId, relation)) throw new PostNotFoundException("Post not found.");
        }

        var attachments = await AttachmentsByPostAsync([post.Id], cancellationToken);
        return PostResponseMapping.ToResponse(post, attachments.GetValueOrDefault(post.Id, []));
    }

    public async Task<PostResponse> UpdatePostAsync(
        Guid postId, string? title, string? body, string? audience, long expectedVersion,
        CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        if (expectedVersion < 1) throw new PostValidationException("Expected version must be positive.");
        if (!PostRules.TryParseAudience(audience, out var parsedAudience))
            throw new PostValidationException("Audience must be public, friends or private.");
        var post = await store.FindPostAsync(postId, cancellationToken);
        if (post is null || post.AuthorId != userId || post.Status != PostStatus.Active)
            throw new PostNotFoundException("Post not found.");
        if (post.Version != expectedVersion)
            throw new PostPreconditionFailedException("The post was changed by another request.");

        var now = clock.GetUtcNow();
        if (post.Update(title, body, parsedAudience, now))
        {
            store.StageOutbox(ContentEvents.Create(
                ContentEventTypes.PostUpdated, post.Id, post.Version, now,
                new { postId = post.Id, authorId = post.AuthorId, audience = PostRules.AudienceName(post.Audience) }));
            await store.SaveChangesAsync(cancellationToken);
        }

        var attachments = await AttachmentsByPostAsync([post.Id], cancellationToken);
        return PostResponseMapping.ToResponse(post, attachments.GetValueOrDefault(post.Id, []));
    }

    public async Task DeletePostAsync(Guid postId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var post = await store.FindPostAsync(postId, cancellationToken);
        if (post is null || post.AuthorId != userId) throw new PostNotFoundException("Post not found.");
        if (post.Status == PostStatus.Deleted) return;
        var now = clock.GetUtcNow();
        post.Delete(now);
        foreach (var media in await store.FindAttachedMediaAsync(postId, cancellationToken))
        {
            if (media.PurgedAt is null) media.Purge(now);
        }

        store.StageOutbox(ContentEvents.Create(
            ContentEventTypes.PostDeleted, post.Id, post.Version, now,
            new { postId = post.Id, authorId = post.AuthorId }));
        await store.SaveChangesAsync(cancellationToken);
    }

    public async Task<PostPageResponse> ListMyPostsAsync(
        string? cursorToken, int? limit, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var pageSize = ParseLimit(limit);
        var cursor = string.IsNullOrEmpty(cursorToken) ? null : PostCursor.Decode(cursorToken);
        var items = await store.ListByAuthorAsync(
            userId, [PostStatus.Active, PostStatus.Removed], null, cursor, pageSize + 1, cancellationToken);
        return await ToPageAsync(items, pageSize, cancellationToken);
    }

    public async Task<PostPageResponse> ListAuthorPostsAsync(
        Guid authorId, string? cursorToken, int? limit, CancellationToken cancellationToken)
    {
        var viewerId = await access.RequireUserAsync(cancellationToken);
        if (authorId == Guid.Empty) throw new PostValidationException("Author ID is required.");
        var pageSize = ParseLimit(limit);
        var cursor = string.IsNullOrEmpty(cursorToken) ? null : PostCursor.Decode(cursorToken);
        IReadOnlyCollection<PostAudience> audiences;
        if (authorId == viewerId)
        {
            audiences = [PostAudience.Public, PostAudience.Friends, PostAudience.Private];
        }
        else
        {
            var author = await identity.GetStatusAsync(authorId, cancellationToken);
            if (author.Outcome == AccountStatusOutcome.Unavailable)
                throw new ContentDependencyUnavailableException("Account status could not be verified.");
            if (author.Account is not { Eligible: true }) return new PostPageResponse([], null);
            var relations = await socialGraph.EvaluateAsync(viewerId, [authorId], cancellationToken);
            var relation = relations.FirstOrDefault(item => item.TargetId == authorId);
            if (relation is null || relation.BlockedEitherWay) return new PostPageResponse([], null);
            audiences = relation.IsFriend
                ? [PostAudience.Public, PostAudience.Friends]
                : [PostAudience.Public];
        }

        var items = await store.ListByAuthorAsync(
            authorId, [PostStatus.Active], audiences, cursor, pageSize + 1, cancellationToken);
        return await ToPageAsync(items, pageSize, cancellationToken);
    }

    public async Task<AuthorizedPostsResponse> AuthorizePostsAsync(
        Guid viewerId, IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken)
    {
        if (viewerId == Guid.Empty) throw new PostValidationException("Viewer ID is required.");
        if (postIds.Count > MaxAuthorizedBatchSize)
            throw new PostValidationException($"At most {MaxAuthorizedBatchSize} post IDs can be authorized at once.");
        if (postIds.Any(id => id == Guid.Empty))
            throw new PostValidationException("Post IDs must be nonempty.");
        var ids = postIds.Distinct().ToArray();
        if (ids.Length == 0) return new AuthorizedPostsResponse(viewerId, []);

        var viewer = await identity.GetStatusAsync(viewerId, cancellationToken);
        if (viewer.Outcome == AccountStatusOutcome.Unavailable)
            throw new ContentDependencyUnavailableException("Account status could not be verified.");
        if (viewer.Account is not { Eligible: true })
            return new AuthorizedPostsResponse(viewerId, ids.Select(id => new AuthorizedPostItem(id, false, null)).ToList());

        var posts = (await store.FindPostsAsync(ids, cancellationToken)).ToDictionary(post => post.Id);
        var activePosts = posts.Values.Where(post => post.Status == PostStatus.Active).ToList();
        var attachments = await AttachmentsByPostAsync(
            activePosts.Select(post => post.Id).ToArray(), cancellationToken);
        var authorIds = activePosts
            .Where(post => post.AuthorId != viewerId)
            .Select(post => post.AuthorId)
            .Distinct()
            .ToArray();
        var authorEligibility = new Dictionary<Guid, bool>();
        foreach (var authorId in authorIds)
        {
            var lookup = await identity.GetStatusAsync(authorId, cancellationToken);
            if (lookup.Outcome == AccountStatusOutcome.Unavailable)
                throw new ContentDependencyUnavailableException("Account status could not be verified.");
            authorEligibility[authorId] = lookup.Account is { Eligible: true };
        }

        var relations = authorIds.Length == 0
            ? new Dictionary<Guid, RelationshipAuthorization>()
            : (await socialGraph.EvaluateAsync(viewerId, authorIds, cancellationToken))
                .ToDictionary(item => item.TargetId);
        var results = new List<AuthorizedPostItem>(ids.Length);
        foreach (var id in ids)
        {
            if (!posts.TryGetValue(id, out var post) || post.Status != PostStatus.Active)
            {
                results.Add(new AuthorizedPostItem(id, false, null));
                continue;
            }

            if (post.AuthorId == viewerId)
            {
                results.Add(new AuthorizedPostItem(
                    id, true, PostResponseMapping.ToAuthorizedSummary(post, attachments.GetValueOrDefault(id, []))));
                continue;
            }

            if (!authorEligibility.GetValueOrDefault(post.AuthorId) || !relations.TryGetValue(post.AuthorId, out var relation) ||
                !IsVisible(post, viewerId, relation))
            {
                results.Add(new AuthorizedPostItem(id, false, null));
                continue;
            }

            results.Add(new AuthorizedPostItem(
                id, true, PostResponseMapping.ToAuthorizedSummary(post, attachments.GetValueOrDefault(id, []))));
        }

        return new AuthorizedPostsResponse(viewerId, results);
    }

    private async Task<PostPageResponse> ToPageAsync(
        IReadOnlyList<Post> items, int pageSize, CancellationToken cancellationToken)
    {
        var hasMore = items.Count > pageSize;
        var page = items.Take(pageSize).ToList();
        var nextCursor = hasMore && page.Count > 0 ? PostCursor.Encode(page[^1]) : null;
        var attachments = await AttachmentsByPostAsync(page.Select(post => post.Id).ToArray(), cancellationToken);
        return new PostPageResponse(
            page.Select(post => PostResponseMapping.ToResponse(post, attachments.GetValueOrDefault(post.Id, []))).ToList(),
            nextCursor);
    }

    private async Task<Dictionary<Guid, IReadOnlyList<PostAttachmentSummary>>> AttachmentsByPostAsync(
        Guid[] postIds, CancellationToken cancellationToken)
    {
        if (postIds.Length == 0) return [];
        var data = await store.ListAttachmentsAsync(postIds, cancellationToken);
        return data.GroupBy(item => item.PostId).ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<PostAttachmentSummary>)group
                .OrderBy(item => item.Position)
                .Select(item => PostResponseMapping.ToAttachmentSummary(
                    item.MediaId, item.Kind, item.Alt, item.Width, item.Height, item.DurationMs, item.Variants))
                .ToList());
    }

    private static PostAttachmentSummary ToAttachmentSummary(MediaAsset media, string? alt) =>
        PostResponseMapping.ToAttachmentSummary(
            media.Id, MediaPolicy.KindName(media.Kind), alt, media.Width, media.Height, media.DurationMs,
            PostResponseMapping.ToVariantSummaries(media.Variants));

    private static List<(Guid MediaId, string? Alt)> ValidateAttachments(
        IReadOnlyList<PostAttachmentInput> attachments)
    {
        if (attachments.Count > PostRules.MaxAttachments)
            throw new PostValidationException($"At most {PostRules.MaxAttachments} attachments are allowed.");
        var normalized = new List<(Guid MediaId, string? Alt)>(attachments.Count);
        var seen = new HashSet<Guid>();
        foreach (var attachment in attachments)
        {
            if (attachment.MediaId == Guid.Empty)
                throw new PostValidationException("Attachment IDs must be nonempty.");
            if (!seen.Add(attachment.MediaId))
                throw new PostValidationException("An attachment can only be used once per post.");
            var alt = string.IsNullOrWhiteSpace(attachment.Alt) ? null : attachment.Alt.Trim();
            if (alt is { Length: > MediaPolicy.MaxAltLength })
                throw new PostValidationException($"Attachment alt text must be at most {MediaPolicy.MaxAltLength} characters.");
            normalized.Add((attachment.MediaId, alt));
        }

        return normalized;
    }

    private static bool IsVisible(Post post, Guid viewerId, RelationshipAuthorization? relation)
    {
        if (post.Status != PostStatus.Active) return false;
        if (post.AuthorId == viewerId) return true;
        if (relation is null || relation.BlockedEitherWay) return false;
        return post.Audience switch
        {
            PostAudience.Public => true,
            PostAudience.Friends => relation.IsFriend && relation.CanInteract,
            PostAudience.Private => false,
            _ => false,
        };
    }

    private static string ValidateIdempotencyKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new PostValidationException("Idempotency-Key header is required.");
        if (key.Length > PostRules.MaxIdempotencyKeyLength)
            throw new PostValidationException(
                $"Idempotency-Key must be at most {PostRules.MaxIdempotencyKeyLength} characters.");
        if (key.Any(character => char.IsControl(character) || char.IsWhiteSpace(character)))
            throw new PostValidationException("Idempotency-Key contains unsupported characters.");
        return key;
    }

    private static string RequestFingerprint(
        string? title, string body, PostAudience audience, List<(Guid MediaId, string? Alt)> attachments)
    {
        var canonical = attachments.Count == 0
            ? JsonSerializer.Serialize(new
            {
                title,
                body,
                audience = PostRules.AudienceName(audience),
            }, ContentJson.Options)
            : JsonSerializer.Serialize(new
            {
                title,
                body,
                audience = PostRules.AudienceName(audience),
                attachments = attachments.Select(item => new { mediaId = item.MediaId, alt = item.Alt }).ToArray(),
            }, ContentJson.Options);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static PostResponse DeserializeResponse(string json) =>
        JsonSerializer.Deserialize<PostResponse>(json, ContentJson.Options)
        ?? throw new InvalidOperationException("Stored idempotency response is invalid.");

    private static int ParseLimit(int? limit) =>
        limit is null ? DefaultPageSize : limit is >= 1 and <= MaxPageSize
            ? limit.Value
            : throw new PostValidationException($"limit must be between 1 and {MaxPageSize}.");
}
