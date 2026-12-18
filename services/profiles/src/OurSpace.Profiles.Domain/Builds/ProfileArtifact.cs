namespace OurSpace.Profiles.Domain;

/// <summary>
/// Immutable output of a successful build attempt (ADR-003). Exact HTML bytes and response headers are stored,
/// because artifact identity includes response policy (docs/RUNTIME_V1_CONTRACT.md).
/// </summary>
public sealed class ProfileArtifact
{
    public const int MaxHtmlBytes = 2 * 1024 * 1024;

    private ProfileArtifact() { }

    public Guid Id { get; private set; }
    public Guid ProfileId { get; private set; }
    public Guid RevisionId { get; private set; }
    public Guid BuildJobId { get; private set; }
    public Guid BuildAttemptId { get; private set; }
    public string ArtifactFormatVersion { get; private set; } = string.Empty;
    public string RuntimeVersion { get; private set; } = string.Empty;
    public string PolicyVersion { get; private set; } = string.Empty;
    public int ContentVersion { get; private set; }
    public string SourceDigest { get; private set; } = string.Empty;
    public string RuntimeDigest { get; private set; } = string.Empty;
    public string HtmlDigest { get; private set; } = string.Empty;
    public string HeadersDigest { get; private set; } = string.Empty;
    public string Html { get; private set; } = string.Empty;

    /// <summary>Response headers as a JSON object of string values.</summary>
    public string Headers { get; private set; } = "{}";

    /// <summary>The runtime's artifact metadata document as produced by assembleArtifact.</summary>
    public string Metadata { get; private set; } = "{}";

    /// <summary>The avatar asset embedded in this artifact, if any. Used to keep live assets until publication changes.</summary>
    public Guid? AvatarAssetId { get; private set; }

    /// <summary>
    /// Set by the retention policy when the HTML bytes were removed to reclaim space. The row, its provenance and
    /// the publication history remain, but the artifact can no longer be previewed or published.
    /// </summary>
    public DateTimeOffset? PurgedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsPurged => PurgedAt is not null;

    public void Purge(DateTimeOffset now)
    {
        if (PurgedAt is not null) return;
        Html = string.Empty;
        PurgedAt = BuildJob.Truncate(now);
    }

    /// <summary>
    /// Materializes a freshly re-rendered rendition of a cold artifact. The artifact's identity (revision,
    /// source digest, original build provenance, creation time) never changes; only the derived HTML and its
    /// digests are replaced.
    /// </summary>
    public void Hydrate(VerifiedArtifact verified)
    {
        if (PurgedAt is null) return;
        ArgumentNullException.ThrowIfNull(verified);
        ArtifactFormatVersion = verified.ArtifactFormatVersion;
        RuntimeVersion = verified.RuntimeVersion;
        PolicyVersion = verified.PolicyVersion;
        RuntimeDigest = verified.RuntimeDigest;
        HtmlDigest = verified.HtmlDigest;
        HeadersDigest = verified.HeadersDigest;
        Html = verified.Html;
        Headers = verified.HeadersJson;
        Metadata = verified.MetadataJson;
        PurgedAt = null;
    }

    public static ProfileArtifact Create(
        Guid id, BuildJob job, BuildAttempt attempt, ProfileRevision revision, VerifiedArtifact verified,
        DateTimeOffset now, Guid? avatarAssetId = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(verified);
        if (job.RevisionId != revision.Id || attempt.JobId != job.Id)
        {
            throw new ArgumentException("Artifact provenance does not match its job and revision.");
        }

        return new ProfileArtifact
        {
            Id = id,
            ProfileId = revision.ProfileId,
            RevisionId = revision.Id,
            BuildJobId = job.Id,
            BuildAttemptId = attempt.Id,
            ArtifactFormatVersion = verified.ArtifactFormatVersion,
            RuntimeVersion = verified.RuntimeVersion,
            PolicyVersion = verified.PolicyVersion,
            ContentVersion = job.ContentVersion,
            SourceDigest = verified.SourceDigest,
            RuntimeDigest = verified.RuntimeDigest,
            HtmlDigest = verified.HtmlDigest,
            HeadersDigest = verified.HeadersDigest,
            Html = verified.Html,
            Headers = verified.HeadersJson,
            Metadata = verified.MetadataJson,
            AvatarAssetId = avatarAssetId,
            CreatedAt = BuildJob.Truncate(now),
        };
    }
}

/// <summary>Artifact fields whose digests and provenance were checked by <c>ArtifactVerifier</c>.</summary>
public sealed record VerifiedArtifact(
    string ArtifactFormatVersion,
    string RuntimeVersion,
    string PolicyVersion,
    string SourceDigest,
    string RuntimeDigest,
    string HtmlDigest,
    string HeadersDigest,
    string Html,
    string HeadersJson,
    string MetadataJson,
    IReadOnlyDictionary<string, string> HeaderValues);
