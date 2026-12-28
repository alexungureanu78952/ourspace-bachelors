namespace OurSpace.Content.Domain;

public enum PostAudience
{
    Public,
    Friends,
    Private,
}

public enum PostStatus
{
    Active,
    Deleted,
    Removed,
}

public static class PostRules
{
    public const int MaxTitleLength = 120;
    public const int MaxBodyLength = 2000;
    public const int MaxAttachments = 4;
    public const int MaxIdempotencyKeyLength = 128;

    public static string AudienceName(PostAudience audience) => audience switch
    {
        PostAudience.Public => "public",
        PostAudience.Friends => "friends",
        PostAudience.Private => "private",
        _ => throw new ArgumentOutOfRangeException(nameof(audience)),
    };

    public static string StatusName(PostStatus status) => status switch
    {
        PostStatus.Active => "active",
        PostStatus.Deleted => "deleted",
        PostStatus.Removed => "removed",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public static bool TryParseAudience(string? value, out PostAudience audience)
    {
        switch (value)
        {
            case "public":
                audience = PostAudience.Public;
                return true;
            case "friends":
                audience = PostAudience.Friends;
                return true;
            case "private":
                audience = PostAudience.Private;
                return true;
            default:
                audience = default;
                return false;
        }
    }

    public static string? NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        foreach (var character in title)
        {
            if (character is '\n' or '\r' or '\t' || char.IsControl(character))
                throw new PostValidationException("Title cannot contain control characters or line breaks.");
        }

        var normalized = title.Trim();
        if (normalized.Length > MaxTitleLength)
            throw new PostValidationException($"Title must be at most {MaxTitleLength} characters.");
        return normalized;
    }

    public static string NormalizeBody(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) throw new PostValidationException("Post body is required.");
        var normalized = body.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        foreach (var character in normalized)
        {
            if (character != '\n' && character != '\t' && char.IsControl(character))
                throw new PostValidationException("Post body contains unsupported control characters.");
        }

        normalized = normalized.Trim();
        if (normalized.Length == 0) throw new PostValidationException("Post body is required.");
        if (normalized.Length > MaxBodyLength)
            throw new PostValidationException($"Post body must be at most {MaxBodyLength} characters.");
        return normalized;
    }
}

public sealed class Post
{
    private Post()
    {
    }

    public Guid Id { get; private set; }
    public Guid AuthorId { get; private set; }
    public string? Title { get; private set; }
    public string Body { get; private set; } = string.Empty;
    public PostAudience Audience { get; private set; }
    public PostStatus Status { get; private set; }
    public long Version { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? EditedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public DateTimeOffset? RemovedAt { get; private set; }

    public static Post Create(
        Guid id, Guid authorId, string? title, string body, PostAudience audience, DateTimeOffset now)
    {
        if (id == Guid.Empty) throw new PostValidationException("Post ID is required.");
        if (authorId == Guid.Empty) throw new PostValidationException("Author ID is required.");
        return new Post
        {
            Id = id,
            AuthorId = authorId,
            Title = PostRules.NormalizeTitle(title),
            Body = PostRules.NormalizeBody(body),
            Audience = audience,
            Status = PostStatus.Active,
            Version = 1,
            CreatedAt = now,
        };
    }

    public bool Update(string? title, string? body, PostAudience audience, DateTimeOffset now)
    {
        if (Status != PostStatus.Active) throw new PostConflictException("Only active posts can be edited.");
        var normalizedTitle = PostRules.NormalizeTitle(title);
        var normalizedBody = PostRules.NormalizeBody(body);
        if (normalizedTitle == Title && normalizedBody == Body && audience == Audience) return false;
        Title = normalizedTitle;
        Body = normalizedBody;
        Audience = audience;
        Version++;
        EditedAt = now;
        return true;
    }

    public bool Delete(DateTimeOffset now)
    {
        if (Status == PostStatus.Deleted) return false;
        Status = PostStatus.Deleted;
        DeletedAt = now;
        Version++;
        return true;
    }
}
