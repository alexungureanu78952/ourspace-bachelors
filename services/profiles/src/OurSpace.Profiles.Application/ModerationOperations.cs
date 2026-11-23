using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed class ModerationSettings
{
    /// <summary>Local/operator allow-list of human moderators. Empty means no human moderator access.</summary>
    public List<Guid> ModeratorUserIds { get; set; } = [];
}

public sealed record ModerationReviewSummary(
    Guid Id, Guid ProfileId, Guid ArtifactId, string Status, string? Reason, string? Categories,
    string? HumanNotes, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record ModerationReviewDetail(
    ModerationReviewSummary Review, ProfileContent Content, string Handle, string DisplayName);

public sealed record ModerationClaim(
    Guid ReviewId, long FencingToken, DateTimeOffset LeaseExpiresAt,
    string DisplayName, string Tagline, string Mood, string Bio,
    IReadOnlyList<ProfileContentSection> Sections,
    IReadOnlyList<ProfileContentList> Lists,
    IReadOnlyList<ProfileContentFacts> Facts);

public sealed class ModerationForbiddenException() : Exception("Human moderator access is required.");
public sealed class ModerationStateException(string message) : Exception(message);

/// <summary>
/// AI-first, human-confirmed moderation. The AI moderator receives the consented profile content only. A review
/// becomes public only after a human moderator approves it; deterministic publication validation still runs first.
/// </summary>
public sealed class ModerationOperations(
    IProfileStore profiles, IModerationStore reviews, ICurrentUser currentUser,
    ModerationSettings settings, TimeProvider clock)
{
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(120);

    public bool IsModerator() =>
        currentUser.UserId is { } id && settings.ModeratorUserIds.Contains(id);

    public async Task<IReadOnlyList<ModerationReviewSummary>?> ListAsync(CancellationToken cancellationToken)
    {
        if (!IsModerator()) throw new ModerationForbiddenException();
        var pending = await reviews.ListPendingHumanAsync(cancellationToken);
        return pending.Select(ToSummary).ToList();
    }

    public async Task<ModerationReviewDetail?> GetDetailAsync(Guid reviewId, CancellationToken cancellationToken)
    {
        if (!IsModerator()) throw new ModerationForbiddenException();
        var review = await reviews.FindAsync(reviewId, cancellationToken);
        if (review is null) return null;
        var profile = await profiles.FindAsync(review.ProfileId, cancellationToken);
        if (profile is null) return null;
        return new ModerationReviewDetail(ToSummary(review), profile.GetContent(), profile.Handle, profile.DisplayName);
    }

    public async Task<ModerationReviewSummary?> DecideAsync(
        Guid reviewId, bool approve, string? notes, CancellationToken cancellationToken)
    {
        if (!IsModerator()) throw new ModerationForbiddenException();
        var userId = currentUser.UserId ?? throw new UnauthorizedAccessException();
        var review = await reviews.FindAsync(reviewId, cancellationToken);
        if (review is null) return null;
        try
        {
            review.Decide(userId, approve, notes, clock.GetUtcNow());
        }
        catch (InvalidOperationException exception)
        {
            throw new ModerationStateException(exception.Message);
        }

        await reviews.SaveAsync(review, cancellationToken);
        return ToSummary(review);
    }

    public async Task<ModerationClaim?> ClaimAsync(CancellationToken cancellationToken)
    {
        var review = await reviews.ClaimNextAsync(clock.GetUtcNow(), Lease, cancellationToken);
        if (review is null) return null;
        var profile = await profiles.FindAsync(review.ProfileId, cancellationToken)
            ?? throw new InvalidOperationException("A moderation review's profile is missing.");
        var content = profile.GetContent();
        return new ModerationClaim(
            review.Id, review.FencingToken, review.LeaseExpiresAt!.Value,
            content.DisplayName, content.Tagline, content.Mood, content.Bio,
            content.Sections, content.Lists, content.Facts);
    }

    public async Task HeartbeatAsync(Guid reviewId, long fencingToken, CancellationToken cancellationToken)
    {
        var review = await reviews.FindAsync(reviewId, cancellationToken)
            ?? throw new StaleModerationLeaseException();
        review.Heartbeat(fencingToken, clock.GetUtcNow(), Lease);
        await reviews.SaveAsync(review, cancellationToken);
    }

    public async Task CompleteAiAsync(
        Guid reviewId, long fencingToken, bool? approved, string provider, string model,
        string categories, string reason, CancellationToken cancellationToken)
    {
        var review = await reviews.FindAsync(reviewId, cancellationToken)
            ?? throw new StaleModerationLeaseException();
        var now = clock.GetUtcNow();
        if (approved is { } decision)
            review.ReportAi(fencingToken, decision, provider, model, categories, reason, now);
        else
            review.ReportAiFailure(fencingToken, reason, now);
        await reviews.SaveAsync(review, cancellationToken);
    }

    public async Task<ModerationReviewSummary?> GetForArtifactAsync(
        Guid profileId, Guid artifactId, CancellationToken cancellationToken)
    {
        var review = await reviews.FindByArtifactAsync(profileId, artifactId, cancellationToken);
        return review is null ? null : ToSummary(review);
    }

    internal static ModerationReviewSummary ToSummary(ModerationReview review) => new(
        review.Id, review.ProfileId, review.ArtifactId, review.Status switch
        {
            ModerationStatus.PendingAi => "pending_ai",
            ModerationStatus.PendingHuman => "pending_human",
            ModerationStatus.Approved => "approved",
            ModerationStatus.Rejected => "rejected",
            _ => "unknown",
        },
        review.AiReason, review.AiCategories, review.HumanNotes, review.CreatedAt, review.UpdatedAt);
}
