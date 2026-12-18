using System.Text.RegularExpressions;

namespace OurSpace.Profiles.Domain;

public sealed class Profile
{
    private static readonly Regex HandlePattern = new("^[a-z0-9](?:[a-z0-9-]{1,28}[a-z0-9])?$", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> ReservedHandles = new(StringComparer.Ordinal)
    {
        "p", "api", "bff", "account", "admin", "administrator", "profile", "profiles", "edit",
        "editor", "design", "create", "content", "health", "mail", "www", "support", "help",
        "signin", "signup", "login", "logout", "settings", "root", "system", "ourspace",
    };

    private Profile() { }

    private Profile(Guid id, Guid ownerId, string displayName, string bio, string handle, DateTimeOffset createdAt)
    {
        Id = id;
        OwnerId = ownerId;
        DisplayName = displayName;
        Bio = bio;
        Handle = handle;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    /// <summary>Lowercase public address segment; unique and never a route or impersonation word.</summary>
    public string Handle { get; private set; } = string.Empty;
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
        content = content.Normalize();
        content.Validate();
        Content = content.Serialize();
        DisplayName = content.DisplayName.Trim();
        Bio = content.Bio.Trim();
        ContentVersion++;
    }

    public static Profile Create(Guid id, Guid ownerId, string displayName, string bio, DateTimeOffset createdAt) =>
        Create(id, ownerId, displayName, bio, null, createdAt);

    public static Profile Create(
        Guid id, Guid ownerId, string displayName, string bio, string? handle, DateTimeOffset createdAt)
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

        return new Profile(id, ownerId, normalized, normalizedBio,
            handle is null ? GenerateHandle(normalized, id) : NormalizeHandle(handle),
            createdAt.ToUniversalTime());
    }

    public void SetHandle(string handle) => Handle = NormalizeHandle(handle);

    public void Update(string displayName, string bio, string? handle = null)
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
        if (handle is not null) SetHandle(handle);
        if (Content is not null)
        {
            // Keep a v2 document in step when the legacy profile form edits name or bio.
            Content = (GetContent() with { DisplayName = normalized, Bio = normalizedBio }).Serialize();
            ContentVersion++;
        }
    }

    public bool IsOwnedBy(Guid userId) => OwnerId == userId;

    private static string NormalizeHandle(string handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        var normalized = handle.Trim().ToLowerInvariant();
        if (!HandlePattern.IsMatch(normalized) || ReservedHandles.Contains(normalized))
        {
            throw new ProfileValidationException(
                "Username must be 3–30 lowercase letters, digits or hyphens, start and end with a letter or digit, and not be reserved.");
        }

        return normalized;
    }

    private static string GenerateHandle(string displayName, Guid id)
    {
        var slug = Regex.Replace(displayName.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length > 23) slug = slug[..23].TrimEnd('-');
        if (slug.Length == 0) slug = "profile";
        var suffix = id.ToString("N")[..6];
        var candidate = slug + "-" + suffix;
        return ReservedHandles.Contains(candidate) ? "user-" + suffix : candidate;
    }
}
