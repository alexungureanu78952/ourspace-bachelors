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

/// <summary>
/// AI-first moderation. The AI moderator receives the consented profile content and its decision is authoritative:
/// approval makes the page public. A human administrator sees only AI failures and owner appeals. Deterministic
/// publication validation still runs before a page can be published at all.
/// </summary>
public sealed class ModerationOperations(
    IProfileStore profiles, IModerationStore reviews, IArtifactRevocationStore revocations,
    ICurrentUser currentUser, IAccountEligibilityService eligibility, TimeProvider clock)
{
    public const string AdministratorRole = "admin";
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(120);
    private readonly ProfileAccess access = new(currentUser, profiles, eligibility);

    public async Task<bool> IsModeratorAsync(CancellationToken cancellationToken)
    {
        await access.RequireUserAsync(cancellationToken);
        return currentUser.IsInRole(AdministratorRole);
    }

    private async Task RequireModeratorAsync(CancellationToken cancellationToken)
    {
        await access.RequireUserAsync(cancellationToken);
        if (!currentUser.IsInRole(AdministratorRole)) throw new ModerationForbiddenException();
    }

    public async Task<IReadOnlyList<ModerationReviewSummary>> ListAsync(CancellationToken cancellationToken)
    {
        await RequireModeratorAsync(cancellationToken);
        var pending = await reviews.ListPendingHumanAsync(cancellationToken);
        var items = new List<ModerationReviewSummary>(pending.Count);
        foreach (var review in pending)
        {
            var profile = await profiles.FindAsync(review.ProfileId, cancellationToken);
            items.Add(ToSummary(review, profile));
        }

        return items;
    }

    public async Task<ModerationReviewDetail?> GetDetailAsync(Guid reviewId, CancellationToken cancellationToken)
    {
        await RequireModeratorAsync(cancellationToken);
        var review = await reviews.FindAsync(reviewId, cancellationToken);
        if (review is null) return null;
        var profile = await profiles.FindAsync(review.ProfileId, cancellationToken);
        if (profile is null) return null;
        return new ModerationReviewDetail(
            ToSummary(review, profile), profile.GetContent(), profile.Handle, profile.DisplayName);
    }

    /// <summary>The owner disputes an AI rejection and asks a human administrator to decide.</summary>
    public async Task<ModerationReviewSummary?> AppealAsync(
        Guid reviewId, string notes, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var review = await reviews.FindAsync(reviewId, cancellationToken);
        if (review is null) return null;
        var profile = await profiles.FindAsync(review.ProfileId, cancellationToken);
        if (profile is null || !profile.IsOwnedBy(userId)) return null;
        if (await revocations.FindAsync(review.ArtifactId, cancellationToken) is not null)
            throw new ModerationStateException("This page was revoked by an operator and cannot be appealed.");
        try
        {
            review.Appeal(notes, clock.GetUtcNow());
        }
        catch (InvalidOperationException exception)
        {
            throw new ModerationStateException(exception.Message);
        }

        await reviews.SaveAsync(review, cancellationToken);
        return ToSummary(review, profile);
    }

    public async Task<ModerationReviewSummary?> DecideAsync(
        Guid reviewId, bool approve, string? notes, CancellationToken cancellationToken)
    {
        await RequireModeratorAsync(cancellationToken);
        var userId = currentUser.UserId ?? throw new UnauthorizedAccessException();
        var review = await reviews.FindAsync(reviewId, cancellationToken);
        if (review is null) return null;
        var profile = await profiles.FindAsync(review.ProfileId, cancellationToken);
        try
        {
            review.Decide(userId, approve, notes, clock.GetUtcNow());
        }
        catch (InvalidOperationException exception)
        {
            throw new ModerationStateException(exception.Message);
        }

        await reviews.SaveAsync(review, cancellationToken);
        return ToSummary(review, profile);
    }

    public async Task<ModerationClaim?> ClaimAsync(CancellationToken cancellationToken)
    {
        var review = await reviews.ClaimNextAsync(clock.GetUtcNow(), Lease, cancellationToken);
        if (review is null) return null;
        var profile = await profiles.FindAsync(review.ProfileId, cancellationToken)
            ?? throw new InvalidOperationException("A moderation review's profile is missing.");
        if (await revocations.FindAsync(review.ArtifactId, cancellationToken) is not null)
        {
            review.Revoke("The artifact was revoked before review completed.", clock.GetUtcNow());
            await reviews.SaveAsync(review, cancellationToken);
            return null;
        }

        var content = profile.GetContent();
        return new ModerationClaim(
            review.Id, review.FencingToken, review.LeaseExpiresAt!.Value,
            content.DisplayName, content.Tagline, content.Mood, content.Bio,
            content.Sections, content.Lists, content.Facts, content.Links ?? [], content.Avatar);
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
        var profile = await profiles.FindAsync(review.ProfileId, cancellationToken);
        var content = profile?.GetContent();
        var avatarRequiresHuman = content?.Avatar is not null;
        IReadOnlyList<string> signals = content is null ? [] : ModerationSignals.Inspect(content);
        var now = clock.GetUtcNow();
        if (approved is { } decision)
            review.ReportAi(
                fencingToken, decision, provider, model, categories, reason, avatarRequiresHuman, signals, now);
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

    internal static ModerationReviewSummary ToSummary(ModerationReview review, Profile? profile = null) => new(
        review.Id, review.ProfileId, review.ArtifactId, review.Status switch
        {
            ModerationStatus.PendingAi => "pending_ai",
            ModerationStatus.PendingHuman => "pending_human",
            ModerationStatus.Approved => "approved",
            ModerationStatus.Rejected => "rejected",
            _ => "unknown",
        },
        review.AiReason, review.AiCategories, review.AppealNotes, review.HumanNotes,
        review.CreatedAt, review.UpdatedAt, profile?.DisplayName, profile?.Handle);
}
