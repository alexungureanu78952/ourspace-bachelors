namespace OurSpace.Profiles.Domain;

/// <summary>
/// An append-only operator decision that disables an artifact for public delivery and for future publication.
/// Revocation never deletes the immutable artifact, so history remains auditable.
/// </summary>
public sealed class ArtifactRevocation
{
    public const int MaxReasonLength = 2000;

    private ArtifactRevocation() { }

    public Guid Id { get; private set; }
    public Guid ArtifactId { get; private set; }
    public Guid ProfileId { get; private set; }
    public Guid RevokedBy { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }

    public static ArtifactRevocation Create(
        Guid id, Guid artifactId, Guid profileId, Guid revokedBy, string reason, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(artifactId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(profileId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(revokedBy, Guid.Empty);
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A revocation reason is required.", nameof(reason));
        var trimmed = reason.Trim();
        return new ArtifactRevocation
        {
            Id = id,
            ArtifactId = artifactId,
            ProfileId = profileId,
            RevokedBy = revokedBy,
            Reason = trimmed.Length <= MaxReasonLength ? trimmed : trimmed[..MaxReasonLength],
            CreatedAt = now.ToUniversalTime(),
        };
    }
}
