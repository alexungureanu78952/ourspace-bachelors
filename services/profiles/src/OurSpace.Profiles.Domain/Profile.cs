namespace OurSpace.Profiles.Domain;

public sealed class Profile
{
    private Profile() { }

    private Profile(Guid id, Guid ownerId, string displayName, string bio, DateTimeOffset createdAt)
    {
        Id = id;
        OwnerId = ownerId;
        DisplayName = displayName;
        Bio = bio;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    public string Bio { get; private set; } = string.Empty;

    /// <summary>profile-data-v2 JSON; null for profiles created before the document format.</summary>
    public string? Content { get; private set; }

    /// <summary>Optimistic concurrency token for the content form (also the If-Match value).</summary>
    public int ContentVersion { get; private set; } = 1;

    public DateTimeOffset CreatedAt { get; private set; }
    public bool IsArchived { get; private set; }

    public ProfileContent GetContent() =>
        Content is null ? ProfileContent.FromLegacy(DisplayName, Bio) : ProfileContent.Parse(Content);

    /// <summary>Replaces the content and keeps the legacy display name and bio columns in step.</summary>
    public void SetContent(ProfileContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        content.Validate();
        Content = content.Serialize();
        DisplayName = content.DisplayName.Trim();
        Bio = content.Bio.Trim();
        ContentVersion++;
    }

    public static Profile Create(Guid id, Guid ownerId, string displayName, string bio, DateTimeOffset createdAt)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(ownerId, Guid.Empty);
        ArgumentNullException.ThrowIfNull(displayName);
        var normalized = displayName.Trim();
        if (normalized.Length is 0 or > 200 || displayName.Any(char.IsControl))
        {
            throw new ProfileValidationException("Display name must contain 1–200 characters without control characters.");
        }

        ArgumentNullException.ThrowIfNull(bio);
        var normalizedBio = bio.Trim();
        if (normalizedBio.Length > 2000 || bio.Any(c => char.IsControl(c) && c != '\n' && c != '\r'))
        {
            throw new ProfileValidationException("Bio must be at most 2000 characters without control characters.");
        }

        return new Profile(id, ownerId, normalized, normalizedBio, createdAt.ToUniversalTime());
    }

    public void Update(string displayName, string bio)
    {
        ArgumentNullException.ThrowIfNull(displayName);
        var normalized = displayName.Trim();
        if (normalized.Length is 0 or > 200 || displayName.Any(char.IsControl))
        {
            throw new ProfileValidationException("Display name must contain 1–200 characters without control characters.");
        }

        ArgumentNullException.ThrowIfNull(bio);
        var normalizedBio = bio.Trim();
        if (normalizedBio.Length > 2000 || bio.Any(c => char.IsControl(c) && c != '\n' && c != '\r'))
        {
            throw new ProfileValidationException("Bio must be at most 2000 characters without control characters.");
        }

        DisplayName = normalized;
        Bio = normalizedBio;
        if (Content is not null)
        {
            // Keep a v2 document in step when the legacy profile form edits name or bio.
            Content = (GetContent() with { DisplayName = normalized, Bio = normalizedBio }).Serialize();
            ContentVersion++;
        }
    }

    public bool IsOwnedBy(Guid userId) => OwnerId == userId;
}
