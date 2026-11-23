using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OurSpace.Profiles.Domain;

/// <summary>
/// profile-data-v2 (PROFILE_DOCUMENT_SPEC.md section 4). Content is personal, never sent to the AI
/// provider, and is bound by the trusted renderer when a document artifact is assembled.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileContent(
    [property: JsonPropertyName("schemaVersion")] string SchemaVersion,
    [property: JsonPropertyName("displayName")] string DisplayName,
    [property: JsonPropertyName("tagline")] string Tagline,
    [property: JsonPropertyName("mood")] string Mood,
    [property: JsonPropertyName("bio")] string Bio,
    [property: JsonPropertyName("sections")] IReadOnlyList<ProfileContentSection> Sections,
    [property: JsonPropertyName("lists")] IReadOnlyList<ProfileContentList> Lists,
    [property: JsonPropertyName("facts")] IReadOnlyList<ProfileContentFacts> Facts,
    [property: JsonPropertyName("links")] IReadOnlyList<ProfileContentLink>? Links = null,
    [property: JsonPropertyName("avatar")] ProfileContentAvatar? Avatar = null)
{
    public const string SchemaVersionV2 = "profile-data-v2";
    private const int MaxDisplayName = 200;
    private const int MaxTagline = 120;
    private const int MaxMood = 80;
    private const int MaxBio = 2000;
    private const int MaxSections = 20;
    private const int MaxSectionHeading = 120;
    private const int MaxSectionBody = 4000;
    private const int MaxLists = 10;
    private const int MaxListTitle = 80;
    private const int MaxListItems = 30;
    private const int MaxListItem = 200;
    private const int MaxFacts = 5;
    private const int MaxFactTitle = 80;
    private const int MaxFactItems = 20;
    private const int MaxFactLabel = 60;
    private const int MaxFactValue = 200;
    private const int MaxLinks = 20;
    private const int MaxLinkLabel = 80;
    private const int MaxLinkUrl = 2048;
    private const int MaxAvatarAlt = 200;

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        WriteIndented = false,
    };

    /// <summary>Maps legacy v1 profile text to v2. Everything new starts empty; section ids become slugs.</summary>
    public static ProfileContent FromLegacy(string displayName, string bio) =>
        new(SchemaVersionV2, displayName, string.Empty, string.Empty, bio, [], [], [], []);

    public static ProfileContent Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        ProfileContent? content;
        try
        {
            content = JsonSerializer.Deserialize<ProfileContent>(json, JsonOptions);
        }
        catch (JsonException)
        {
            throw new ProfileValidationException("Content must be a valid profile-data-v2 JSON document.");
        }

        if (content is null) throw new ProfileValidationException("Content is required.");
        content = content.Normalize();
        content.Validate();
        return content;
    }

    /// <summary>Returns the stored form with external URLs normalized according to the link policy.</summary>
    public ProfileContent Normalize()
    {
        var links = (Links ?? [])
            .Select(link => link with { Url = NormalizeExternalUrl(link.Url) })
            .ToArray();
        var avatar = Avatar;
        if (avatar is not null && Guid.TryParse(avatar.AssetId, out var assetId))
        {
            avatar = avatar with { AssetId = assetId.ToString("N") };
        }

        return this with { Links = links, Avatar = avatar };
    }

    public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);

    public void Validate()
    {
        if (SchemaVersion != SchemaVersionV2)
        {
            throw new ProfileValidationException($"content.schemaVersion must be {SchemaVersionV2}.");
        }

        Text(DisplayName, MaxDisplayName, "displayName", multiline: false, required: true);
        Text(Tagline, MaxTagline, "tagline", multiline: false);
        Text(Mood, MaxMood, "mood", multiline: false);
        Text(Bio, MaxBio, "bio", multiline: true);

        if (Sections is null || Sections.Count > MaxSections)
        {
            throw new ProfileValidationException($"content.sections must contain at most {MaxSections} items.");
        }

        Unique(Sections.Select(item => item.Id), "sections");
        foreach (var section in Sections)
        {
            Id(section.Id, "sections.id");
            Text(section.Heading, MaxSectionHeading, "sections.heading", multiline: false, required: true);
            Text(section.Body, MaxSectionBody, "sections.body", multiline: true);
        }

        if (Lists is null || Lists.Count > MaxLists)
        {
            throw new ProfileValidationException($"content.lists must contain at most {MaxLists} items.");
        }

        Unique(Lists.Select(item => item.Id), "lists");
        foreach (var list in Lists)
        {
            Id(list.Id, "lists.id");
            Text(list.Title, MaxListTitle, "lists.title", multiline: false, required: true);
            if (list.Items is null || list.Items.Count > MaxListItems)
            {
                throw new ProfileValidationException($"lists.items must contain at most {MaxListItems} items.");
            }

            foreach (var item in list.Items) Text(item, MaxListItem, "lists.items", multiline: false, required: true);
        }

        if (Facts is null || Facts.Count > MaxFacts)
        {
            throw new ProfileValidationException($"content.facts must contain at most {MaxFacts} items.");
        }

        Unique(Facts.Select(item => item.Id), "facts");
        foreach (var facts in Facts)
        {
            Id(facts.Id, "facts.id");
            Text(facts.Title, MaxFactTitle, "facts.title", multiline: false);
            if (facts.Items is null || facts.Items.Count > MaxFactItems)
            {
                throw new ProfileValidationException($"facts.items must contain at most {MaxFactItems} items.");
            }

            foreach (var item in facts.Items)
            {
                Text(item.Label, MaxFactLabel, "facts.items.label", multiline: false, required: true);
                Text(item.Value, MaxFactValue, "facts.items.value", multiline: false, required: true);
            }
        }

        var links = Links ?? [];
        if (links.Count > MaxLinks)
        {
            throw new ProfileValidationException($"content.links must contain at most {MaxLinks} items.");
        }

        Unique(links.Select(item => item.Id), "links");
        foreach (var link in links)
        {
            Id(link.Id, "links.id");
            Text(link.Label, MaxLinkLabel, "links.label", multiline: false, required: true);
            NormalizeExternalUrl(link.Url);
        }

        if (Avatar is not null)
        {
            if (Avatar.AssetId is not { Length: 32 } ||
                !Avatar.AssetId.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            {
                throw new ProfileValidationException(
                    "content.avatar.assetId must be a 32-character lowercase hexadecimal asset id.");
            }

            Text(Avatar.Alt, MaxAvatarAlt, "avatar.alt", multiline: false, required: true);
        }
    }

    private static string NormalizeExternalUrl(string? value)
    {
        if (value is null || value.Length is < 1 or > MaxLinkUrl)
        {
            throw new ProfileValidationException(
                $"content.links.url must be 1-{MaxLinkUrl} characters.");
        }

        if (value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            throw new ProfileValidationException(
                "content.links.url must not contain whitespace or control characters.");
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ProfileValidationException("content.links.url must be an absolute https URL.");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo) ||
            uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 ||
            IPAddress.TryParse(uri.IdnHost, out _) ||
            string.IsNullOrEmpty(uri.IdnHost) ||
            uri.IdnHost.Contains(':'))
        {
            throw new ProfileValidationException(
                "content.links.url must use a public hostname without credentials or IP literals.");
        }

        var host = uri.IdnHost.ToLowerInvariant();
        if (host == "localhost" || host.EndsWith(".local", StringComparison.Ordinal) ||
            !host.Contains('.'))
        {
            throw new ProfileValidationException(
                "content.links.url must use a public hostname.");
        }

        return new UriBuilder(uri)
        {
            Scheme = Uri.UriSchemeHttps,
            Host = uri.IdnHost,
            Port = uri.IsDefaultPort ? -1 : uri.Port,
        }.Uri.AbsoluteUri;
    }

    private static void Unique(IEnumerable<string> ids, string field)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!seen.Add(id ?? string.Empty))
            {
                throw new ProfileValidationException($"content.{field} identifiers must be unique.");
            }
        }
    }

    private static void Id(string? value, string field)
    {
        var valid = value is { Length: >= 1 and <= 40 } &&
            value.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
        if (!valid) throw new ProfileValidationException($"content.{field} must match ^[a-z0-9-]{{1,40}}$.");
    }

    private static void Text(string? value, int max, string field, bool multiline, bool required = false)
    {
        if (value is null || (required && value.Trim().Length == 0))
        {
            throw new ProfileValidationException($"content.{field} is required.");
        }

        if (value.Length > max)
        {
            throw new ProfileValidationException($"content.{field} must be at most {max} characters.");
        }

        foreach (var c in value)
        {
            if (char.IsControl(c) && !(multiline && c is '\n' or '\r' or '\t'))
            {
                throw new ProfileValidationException($"content.{field} must not contain control characters.");
            }
        }
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileContentSection(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("heading")] string Heading,
    [property: JsonPropertyName("body")] string Body);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileContentList(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("items")] IReadOnlyList<string> Items);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileContentFacts(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("items")] IReadOnlyList<ProfileContentFactItem> Items);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileContentFactItem(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("value")] string Value);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileContentLink(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("url")] string Url);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileContentAvatar(
    [property: JsonPropertyName("assetId")] string AssetId,
    [property: JsonPropertyName("alt")] string Alt);
