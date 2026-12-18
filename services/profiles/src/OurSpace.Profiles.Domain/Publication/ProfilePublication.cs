namespace OurSpace.Profiles.Domain;

/// <summary>
/// The single pointer from a profile to the artifact visitors currently see (ADR-003). Editing never mutates it;
/// publishing and rollback are explicit versioned changes with an audit record.
/// </summary>
public sealed class ProfilePublication
{
    private ProfilePublication() { }

    public Guid ProfileId { get; private set; }
    public Guid? ArtifactId { get; private set; }
    public int Version { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid UpdatedBy { get; private set; }

    public static ProfilePublication Create(Guid profileId, Guid ownerId, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(profileId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(ownerId, Guid.Empty);
        return new ProfilePublication
        {
            ProfileId = profileId,
            ArtifactId = null,
            Version = 1,
            UpdatedAt = now.ToUniversalTime(),
            UpdatedBy = ownerId,
        };
    }

    public void SetArtifact(Guid? artifactId, Guid actorId, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(actorId, Guid.Empty);
        ArtifactId = artifactId;
        UpdatedAt = now.ToUniversalTime();
        UpdatedBy = actorId;
        Version++;
    }
}

/// <summary>An append-only record of a publish, unpublish or rollback.</summary>
public sealed class PublicationAudit
{
    private PublicationAudit() { }

    public Guid Id { get; private set; }
    public Guid ProfileId { get; private set; }
    public Guid ActorId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public Guid? PreviousArtifactId { get; private set; }
    public Guid? NewArtifactId { get; private set; }
    public int PublicationVersion { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string CorrelationId { get; private set; } = string.Empty;

    /// <summary>The accepted validation report, or null for unpublish.</summary>
    public Guid? ValidationId { get; private set; }

    /// <summary>The moderation review attached to the published artifact, or null for unpublish.</summary>
    public Guid? ModerationReviewId { get; private set; }

    public static PublicationAudit Create(
        Guid profileId,
        Guid actorId,
        string action,
        Guid? previousArtifactId,
        Guid? newArtifactId,
        int publicationVersion,
        DateTimeOffset now,
        string correlationId,
        Guid? validationId = null,
        Guid? moderationReviewId = null)
    {
        return new PublicationAudit
        {
            Id = Guid.NewGuid(),
            ProfileId = profileId,
            ActorId = actorId,
            Action = action,
            PreviousArtifactId = previousArtifactId,
            NewArtifactId = newArtifactId,
            PublicationVersion = publicationVersion,
            CreatedAt = now.ToUniversalTime(),
            CorrelationId = correlationId,
            ValidationId = validationId,
            ModerationReviewId = moderationReviewId,
        };
    }
}

/// <summary>
/// The accepted pre-publication report, stored immutably so the audit can prove what was reviewed before a
/// publication version became visible.
/// </summary>
public sealed class PublicationValidation
{
    private PublicationValidation() { }

    public Guid Id { get; private set; }
    public Guid ProfileId { get; private set; }
    public Guid ArtifactId { get; private set; }
    public string Status { get; private set; } = string.Empty;
    public string Report { get; private set; } = "{}";
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static PublicationValidation Create(
        Guid id, Guid profileId, Guid artifactId, string status, string report, Guid createdBy, DateTimeOffset now) =>
        new()
        {
            Id = id,
            ProfileId = profileId,
            ArtifactId = artifactId,
            Status = status,
            Report = report,
            CreatedBy = createdBy,
            CreatedAt = now.ToUniversalTime(),
        };
}
