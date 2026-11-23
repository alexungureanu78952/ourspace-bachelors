using System.Globalization;
using System.Text.Json;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record PublicationFinding(
    string Code, string Severity, string Message, string Path, string? Recommendation);

public sealed record PublicationValidationResponse(
    Guid ArtifactId,
    Guid RevisionId,
    DateTimeOffset BuiltAt,
    int ContentVersion,
    int CurrentContentVersion,
    IReadOnlyList<PublicationFinding> Errors,
    IReadOnlyList<PublicationFinding> Warnings)
{
    public bool IsValid => Errors.Count == 0;
    public bool RequiresWarningAcknowledgement => Warnings.Count > 0;
}

/// <summary>
/// Pre-publication validation (ADR-018). Errors block; warnings require explicit confirmation. Deterministic
/// checks only: the LLM moderator is a separate content-policy gate added by the moderation step.
/// </summary>
public static class PublicationValidator
{
    private static readonly HashSet<string> AcceptedPolicies =
        new(StringComparer.Ordinal) { "profile-policy-v1", "profile-policy-v2" };
    private static readonly HashSet<string> AcceptedFormats =
        new(StringComparer.Ordinal) { "profile-artifact-v1", "profile-artifact-v2" };

    public static PublicationValidationResponse Validate(Profile profile, ProfileRevision revision, ProfileArtifact artifact)
    {
        var errors = new List<PublicationFinding>();
        var warnings = new List<PublicationFinding>();

        if (artifact.ProfileId != profile.Id || artifact.RevisionId != revision.Id)
        {
            errors.Add(Error("ARTIFACT_MISMATCH", "The artifact does not belong to this revision.", "$"));
        }

        if (!AcceptedFormats.Contains(artifact.ArtifactFormatVersion))
        {
            errors.Add(Error("ARTIFACT_FORMAT", "The artifact format is not accepted for publication.", "$"));
        }

        if (!AcceptedPolicies.Contains(artifact.PolicyVersion))
        {
            errors.Add(Error("ARTIFACT_POLICY", "The artifact policy is not accepted for publication.", "$"));
        }

        if (artifact.ContentVersion != profile.ContentVersion)
        {
            errors.Add(Error(
                "CONTENT_STALE",
                "The content changed after this page was built. Rebuild the page before publishing.",
                "$"));
        }

        ProfileContent content;
        try
        {
            content = profile.GetContent();
            content.Validate();
        }
        catch (ProfileValidationException exception)
        {
            errors.Add(Error("CONTENT_INVALID", exception.Message, "content"));
            return new PublicationValidationResponse(
                artifact.Id, revision.Id, artifact.CreatedAt, artifact.ContentVersion, profile.ContentVersion,
                errors, warnings);
        }

        ValidateContent(content, warnings);
        if (revision.IsDocument && revision.DocumentJson is { } documentJson)
        {
            ValidateDocument(documentJson, content, errors, warnings);
        }

        return new PublicationValidationResponse(
            artifact.Id, revision.Id, artifact.CreatedAt, artifact.ContentVersion, profile.ContentVersion,
            errors, warnings);
    }

    private static void ValidateContent(ProfileContent content, List<PublicationFinding> warnings)
    {
        if (string.IsNullOrWhiteSpace(content.Bio))
        {
            warnings.Add(Warning("CONTENT_BIO_EMPTY", "The bio is empty.", "/bio", "Add a short introduction."));
        }
        else if (content.Bio.Length > 1000)
        {
            warnings.Add(Warning("CONTENT_BIO_LONG", "The bio is longer than 1000 characters.", "/bio",
                "Shorten it if the page should be easy to scan."));
        }

        for (var index = 0; index < content.Sections.Count; index++)
        {
            var section = content.Sections[index];
            if (string.IsNullOrWhiteSpace(section.Heading))
            {
                warnings.Add(Warning("CONTENT_SECTION_HEADING_EMPTY", "A section has no heading.",
                    "/sections/" + index.ToString(CultureInfo.InvariantCulture), "Add a heading or remove the section."));
            }

            if (string.IsNullOrWhiteSpace(section.Body))
            {
                warnings.Add(Warning("CONTENT_SECTION_EMPTY", "A section has no text.",
                    "/sections/" + index.ToString(CultureInfo.InvariantCulture) + "/body",
                    "Add text or remove the section."));
            }
            else if (section.Body.Length > 2000)
            {
                warnings.Add(Warning("CONTENT_SECTION_LONG", "A section is longer than 2000 characters.",
                    "/sections/" + index.ToString(CultureInfo.InvariantCulture) + "/body",
                    "Consider splitting it."));
            }
        }
    }

    private static void ValidateDocument(
        string documentJson, ProfileContent content, List<PublicationFinding> errors, List<PublicationFinding> warnings)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(documentJson);
        }
        catch (JsonException)
        {
            errors.Add(Error("DOCUMENT_INVALID", "The stored layout document is not valid JSON.", "source.files.profile.json"));
            return;
        }

        using (document)
        {
            var root = document.RootElement;
            if (!root.TryGetProperty("layout", out var layout) ||
                !layout.TryGetProperty("regions", out var regions) ||
                !regions.TryGetProperty("main", out var main))
            {
                errors.Add(Error("DOCUMENT_INVALID", "The stored layout document has no main region.", "source.files.profile.json"));
                return;
            }

            var sectionIds = content.Sections.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
            var listIds = content.Lists.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
            var factIds = content.Facts.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
            var referencedSections = new HashSet<string>(StringComparer.Ordinal);
            var referencedLists = new HashSet<string>(StringComparer.Ordinal);
            var referencedFacts = new HashSet<string>(StringComparer.Ordinal);
            var unique = new HashSet<string>(StringComparer.Ordinal);
            var usesAllSections = false;

            void Visit(JsonElement components, string pointer)
            {
                if (components.ValueKind != JsonValueKind.Array) return;
                var index = 0;
                foreach (var component in components.EnumerateArray())
                {
                    var path = pointer + "/" + index.ToString(CultureInfo.InvariantCulture);
                    index++;
                    if (component.ValueKind != JsonValueKind.Object ||
                        !component.TryGetProperty("type", out var typeValue) ||
                        typeValue.ValueKind != JsonValueKind.String)
                    {
                        errors.Add(Error("DOCUMENT_COMPONENT", "A component is malformed.", path));
                        continue;
                    }

                    var type = typeValue.GetString()!;
                    if (type is "header" or "about" or "sections" or "facts" && !unique.Add(type))
                    {
                        errors.Add(Error("DOCUMENT_DUPLICATE", $"The {type} component may appear only once.", path));
                    }

                    if (type == "sections") usesAllSections = true;
                    if (!component.TryGetProperty("contentId", out var contentId) ||
                        contentId.ValueKind != JsonValueKind.String) continue;
                    var id = contentId.GetString()!;
                    switch (type)
                    {
                        case "section":
                            referencedSections.Add(id);
                            if (!sectionIds.Contains(id))
                                errors.Add(Error("CONTENT_MISSING", "The layout references a missing section.", path + "/contentId"));
                            break;
                        case "list":
                            referencedLists.Add(id);
                            if (!listIds.Contains(id))
                                errors.Add(Error("CONTENT_MISSING", "The layout references a missing list.", path + "/contentId"));
                            break;
                        case "facts":
                            referencedFacts.Add(id);
                            if (!factIds.Contains(id))
                                errors.Add(Error("CONTENT_MISSING", "The layout references missing facts.", path + "/contentId"));
                            break;
                    }
                }
            }

            Visit(main, "/layout/regions/main");
            if (regions.TryGetProperty("aside", out var aside)) Visit(aside, "/layout/regions/aside");

            if (!usesAllSections)
                foreach (var section in content.Sections.Where(item => !referencedSections.Contains(item.Id)))
                {
                    warnings.Add(Warning("CONTENT_UNUSED_SECTION",
                        $"The section \"{section.Heading}\" is not placed on the page.", "/sections",
                        "Place it in the layout or remove it."));
                }

            foreach (var list in content.Lists.Where(item => !referencedLists.Contains(item.Id)))
            {
                warnings.Add(Warning("CONTENT_UNUSED_LIST", $"The list \"{list.Title}\" is not placed on the page.",
                    "/lists", "Place it in the layout or remove it."));
            }

            foreach (var facts in content.Facts.Where(item => !referencedFacts.Contains(item.Id)))
            {
                warnings.Add(Warning("CONTENT_UNUSED_FACTS", "The facts are not placed on the page.",
                    "/facts", "Place them in the layout or remove them."));
            }

            ValidateContrast(root, warnings);
        }
    }

    private static void ValidateContrast(JsonElement root, List<PublicationFinding> warnings)
    {
        if (!root.TryGetProperty("theme", out var theme) ||
            !theme.TryGetProperty("palette", out var palette) ||
            palette.ValueKind != JsonValueKind.Object) return;

        string? Color(string name) =>
            palette.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        var text = Color("text");
        var muted = Color("mutedText");
        var surface = Color("surface");
        var accent = Color("accent");
        var accentText = Color("accentText");
        var background = Color("background");
        if (text is null || muted is null || surface is null || accent is null || accentText is null ||
            background is null) return;

        Check(text, surface, "/theme/palette/text", "Text on surface", warnings);
        Check(muted, surface, "/theme/palette/mutedText", "Muted text on surface", warnings);
        Check(accentText, accent, "/theme/palette/accentText", "Accent text on accent", warnings);
        if (theme.TryGetProperty("background", out var bg) &&
            bg.TryGetProperty("kind", out var kind) && kind.GetString() == "solid")
        {
            Check(text, background, "/theme/palette/text", "Text on background", warnings);
        }
        else if (bg.ValueKind == JsonValueKind.Object &&
                 bg.TryGetProperty("stops", out var stops) && stops.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var stop in stops.EnumerateArray())
            {
                var color = stop.TryGetProperty("color", out var value) ? value.GetString() : null;
                if (color is not null)
                    Check(text, color, "/theme/background/stops/" + index.ToString(CultureInfo.InvariantCulture) + "/color",
                        "Text on background stop", warnings);
                index++;
            }
        }
        else
        {
            Check(text, background, "/theme/palette/text", "Text on background", warnings);
        }
    }

    private static void Check(
        string foreground, string background, string path, string label, List<PublicationFinding> warnings)
    {
        var ratio = Contrast(foreground, background);
        if (ratio is not null && ratio < 4.5)
        {
            warnings.Add(Warning("CONTRAST_LOW",
                $"{label}: {ratio.Value.ToString("0.00", CultureInfo.InvariantCulture)}:1 (needs 4.5:1).",
                path, "Choose a lighter or darker color, or confirm this deliberate artistic choice."));
        }
    }

    private static double? Contrast(string foreground, string background)
    {
        var a = Luminance(foreground);
        var b = Luminance(background);
        if (a is null || b is null) return null;
        var light = Math.Max(a.Value, b.Value);
        var dark = Math.Min(a.Value, b.Value);
        return (light + 0.05) / (dark + 0.05);
    }

    private static double? Luminance(string color)
    {
        if (color.Length != 7 || color[0] != '#' ||
            !int.TryParse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
            return null;
        var red = Channel((value >> 16) & 0xFF);
        var green = Channel((value >> 8) & 0xFF);
        var blue = Channel(value & 0xFF);
        return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
    }

    private static double Channel(int value)
    {
        var c = value / 255d;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static PublicationFinding Error(string code, string message, string path) =>
        new(code, "error", message, path, "Fix this before publishing.");

    private static PublicationFinding Warning(string code, string message, string path, string recommendation) =>
        new(code, "warning", message, path, recommendation);
}
