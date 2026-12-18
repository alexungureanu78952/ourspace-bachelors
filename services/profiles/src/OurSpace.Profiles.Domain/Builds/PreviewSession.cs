namespace OurSpace.Profiles.Domain;

/// <summary>
/// Short-lived, capability-style access to one artifact from the content origin, which carries no platform session.
/// Only the SHA-256 of the random token is stored.
/// </summary>
public sealed class PreviewSession
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private PreviewSession() { }

    public Guid Id { get; private set; }
    public Guid ArtifactId { get; private set; }
    public Guid OwnerId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public static PreviewSession Create(Guid id, ProfileArtifact artifact, Guid ownerId, string tokenHash, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        var created = BuildJob.Truncate(now);
        return new PreviewSession { Id = id, ArtifactId = artifact.Id, OwnerId = ownerId, TokenHash = tokenHash, CreatedAt = created, ExpiresAt = created + Lifetime };
    }

    public bool IsValidAt(DateTimeOffset now) => now < ExpiresAt;
}
