using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record ModerationReviewSummary(
    Guid Id, Guid ProfileId, Guid ArtifactId, string Status, string? Reason, string? Categories,
    string? AppealNotes, string? HumanNotes, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    string? DisplayName = null, string? Handle = null);

public sealed record ModerationReviewDetail(
    ModerationReviewSummary Review, ProfileContent Content, string Handle, string DisplayName);

public sealed record ModerationClaim(
    Guid ReviewId, long FencingToken, DateTimeOffset LeaseExpiresAt,
    string DisplayName, string Tagline, string Mood, string Bio,
    IReadOnlyList<ProfileContentSection> Sections,
    IReadOnlyList<ProfileContentList> Lists,
    IReadOnlyList<ProfileContentFacts> Facts,
    IReadOnlyList<ProfileContentLink> Links,
    ProfileContentAvatar? Avatar);

public sealed class ModerationForbiddenException() : Exception("Administrator access is required.");
public sealed class ModerationStateException(string message) : Exception(message);
