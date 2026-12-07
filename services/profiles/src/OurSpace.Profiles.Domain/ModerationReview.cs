namespace OurSpace.Profiles.Domain;

public enum ModerationStatus
{
    PendingAi,
    PendingHuman,
    Approved,
    Rejected,
}

/// <summary>
/// One moderation review per profile/artifact. The AI decision is authoritative; a human administrator only reviews
/// provider failures and owner appeals. A published artifact is visible publicly only when this reaches
/// <see cref="ModerationStatus.Approved"/>.
/// </summary>
public sealed class ModerationReview
{
    public const int MaxAiAttempts = 3;
    public const int MaxReasonLength = 2000;

    private ModerationReview() { }

    public Guid Id { get; private set; }
    public Guid ProfileId { get; private set; }
    public Guid ArtifactId { get; private set; }
    public ModerationStatus Status { get; private set; }
    public int AiAttemptCount { get; private set; }
    public long FencingToken { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }
    public string? AiProvider { get; private set; }
    public string? AiModel { get; private set; }
    public string? AiCategories { get; private set; }
    public string? AiReason { get; private set; }
    public string? AppealNotes { get; private set; }
    public Guid? HumanReviewerId { get; private set; }
    public string? HumanNotes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public bool IsApproved => Status == ModerationStatus.Approved;
    public bool IsTerminal => Status is ModerationStatus.Approved or ModerationStatus.Rejected;

    public static ModerationReview Create(Guid id, Guid profileId, Guid artifactId, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(profileId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(artifactId, Guid.Empty);
        var utc = now.ToUniversalTime();
        return new ModerationReview
        {
            Id = id,
            ProfileId = profileId,
            ArtifactId = artifactId,
            Status = ModerationStatus.PendingAi,
            CreatedAt = utc,
            UpdatedAt = utc,
        };
    }

    public bool IsClaimable(DateTimeOffset now) =>
        Status == ModerationStatus.PendingAi &&
        (LeaseExpiresAt is null || LeaseExpiresAt <= now) &&
        AiAttemptCount < MaxAiAttempts;

    public void Claim(long fencingToken, DateTimeOffset now, TimeSpan lease)
    {
        if (!IsClaimable(now)) throw new InvalidOperationException("The review cannot be claimed.");
        FencingToken = fencingToken;
        LeaseExpiresAt = now.ToUniversalTime() + lease;
        AiAttemptCount++;
        UpdatedAt = now.ToUniversalTime();
    }

    public void Heartbeat(long fencingToken, DateTimeOffset now, TimeSpan lease)
    {
        RequireLease(fencingToken);
        LeaseExpiresAt = now.ToUniversalTime() + lease;
        UpdatedAt = now.ToUniversalTime();
    }

    public void ReportAi(
        long fencingToken, bool approved, string provider, string model, string categories, string reason,
        bool avatarRequiresHuman, DateTimeOffset now) =>
        ReportAi(fencingToken, approved, provider, model, categories, reason, avatarRequiresHuman, [], now);

    /// <summary>
    /// Records the AI decision. Deterministic signals and avatars cannot be overridden by the model: either
    /// downgrades an approval to a human review, and the signals stay visible on the review for the moderator.
    /// </summary>
    public void ReportAi(
        long fencingToken, bool approved, string provider, string model, string categories, string reason,
        bool avatarRequiresHuman, IReadOnlyList<string> signals, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(signals);
        RequireLease(fencingToken);
        var requireHuman = avatarRequiresHuman || signals.Count > 0;
        AiProvider = Clip(provider, 100);
        AiModel = Clip(model, 100);

        var categoryParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(categories)) categoryParts.Add(categories.Trim());
        categoryParts.AddRange(signals);
        if (avatarRequiresHuman) categoryParts.Add("avatar");
        AiCategories = Clip(string.Join(", ", categoryParts), 1000);

        var reasonParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(reason)) reasonParts.Add(reason.Trim());
        if (signals.Count > 0)
            reasonParts.Add("Held for human review because deterministic checks found: " +
                string.Join(", ", signals) + ".");
        if (avatarRequiresHuman) reasonParts.Add("Profile picture requires human review.");
        AiReason = Clip(string.Join(" ", reasonParts), MaxReasonLength);

        Status = approved
            ? requireHuman ? ModerationStatus.PendingHuman : ModerationStatus.Approved
            : ModerationStatus.Rejected;
        LeaseExpiresAt = null;
        UpdatedAt = now.ToUniversalTime();
    }

    public void ReportAiFailure(long fencingToken, string reason, DateTimeOffset now)
    {
        RequireLease(fencingToken);
        AiReason = Clip(reason, MaxReasonLength);
        LeaseExpiresAt = null;
        if (AiAttemptCount >= MaxAiAttempts) Status = ModerationStatus.PendingHuman;
        UpdatedAt = now.ToUniversalTime();
    }

    /// <summary>An operator disabled the artifact. The review can no longer publish or be appealed.</summary>
    public void Revoke(string reason, DateTimeOffset now)
    {
        AiReason = Clip("Revoked: " + reason, MaxReasonLength);
        Status = ModerationStatus.Rejected;
        LeaseExpiresAt = null;
        UpdatedAt = now.ToUniversalTime();
    }

    /// <summary>The owner disputes an AI rejection and asks a human moderator to decide.</summary>
    public void Appeal(string notes, DateTimeOffset now)
    {
        if (Status != ModerationStatus.Rejected)
            throw new InvalidOperationException("Only a rejected review can be appealed.");
        if (string.IsNullOrWhiteSpace(notes))
            throw new InvalidOperationException("A short explanation is required.");
        AppealNotes = Clip(notes.Trim(), MaxReasonLength);
        Status = ModerationStatus.PendingHuman;
        UpdatedAt = now.ToUniversalTime();
    }

    public void Decide(Guid moderatorId, bool approved, string? notes, DateTimeOffset now)
    {
        if (Status != ModerationStatus.PendingHuman)
            throw new InvalidOperationException("Only reviews awaiting human moderation can be decided.");
        ArgumentOutOfRangeException.ThrowIfEqual(moderatorId, Guid.Empty);
        HumanReviewerId = moderatorId;
        HumanNotes = Clip(notes ?? string.Empty, MaxReasonLength);
        Status = approved ? ModerationStatus.Approved : ModerationStatus.Rejected;
        UpdatedAt = now.ToUniversalTime();
    }

    private void RequireLease(long fencingToken)
    {
        if (FencingToken != fencingToken || LeaseExpiresAt is null)
            throw new StaleModerationLeaseException();
    }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];
}

public sealed class StaleModerationLeaseException() : Exception("The moderation lease is no longer held.");
