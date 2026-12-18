namespace OurSpace.Profiles.Domain;

public enum RevisionOrigin
{
    Manual,
    Ai,
    Repair,
}

/// <summary>An immutable source revision of a profile (ADR-003). There are no mutators by design.</summary>
public sealed class ProfileRevision
{
    private ProfileRevision() { }

    private ProfileRevision(Guid id, Guid profileId, Guid? parentRevisionId, RevisionOrigin origin, Guid createdBy, DateTimeOffset createdAt,
        string schemaVersion, string runtimeVersion, string policyVersion, string entryPoint, string authoring,
        string profileTsx, string stylesCss, string? documentJson, string sourceDigest)
    {
        Id = id;
        ProfileId = profileId;
        ParentRevisionId = parentRevisionId;
        Origin = origin;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        SchemaVersion = schemaVersion;
        RuntimeVersion = runtimeVersion;
        PolicyVersion = policyVersion;
        EntryPoint = entryPoint;
        Authoring = authoring;
        ProfileTsx = profileTsx;
        StylesCss = stylesCss;
        DocumentJson = documentJson;
        SourceDigest = sourceDigest;
    }

    public Guid Id { get; private set; }
    public Guid ProfileId { get; private set; }
    public Guid? ParentRevisionId { get; private set; }
    public RevisionOrigin Origin { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Store-assigned, strictly increasing; used only for stable cursor pagination.</summary>
    public long Sequence { get; private set; }

    public string SchemaVersion { get; private set; } = string.Empty;
    public string RuntimeVersion { get; private set; } = string.Empty;
    public string PolicyVersion { get; private set; } = string.Empty;
    public string EntryPoint { get; private set; } = string.Empty;
    public string Authoring { get; private set; } = SourceBundleV2.AuthoringCode;
    public string ProfileTsx { get; private set; } = string.Empty;
    public string StylesCss { get; private set; } = string.Empty;

    /// <summary>The exact profile.json text of a document revision; null for code revisions.</summary>
    public string? DocumentJson { get; private set; }

    public string SourceDigest { get; private set; } = string.Empty;

    public bool IsDocument => SchemaVersion == SourceBundleV2.SchemaVersionV2 && Authoring == SourceBundleV2.AuthoringDocument;

    public static ProfileRevision Create(Guid id, Profile profile, ProfileRevision? parent, RevisionOrigin origin, Guid createdBy, DateTimeOffset createdAt, SourceBundle source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Create(id, profile, parent, origin, createdBy, createdAt,
            source.SchemaVersion, source.RuntimeVersion, source.PolicyVersion, source.EntryPoint,
            SourceBundleV2.AuthoringCode, source.ProfileTsx, source.StylesCss, null, source.Digest);
    }

    public static ProfileRevision Create(Guid id, Profile profile, ProfileRevision? parent, RevisionOrigin origin, Guid createdBy, DateTimeOffset createdAt, SourceBundleV2 source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Create(id, profile, parent, origin, createdBy, createdAt,
            source.SchemaVersion, source.RuntimeVersion, source.PolicyVersion, source.EntryPoint,
            source.Authoring, source.ProfileTsx, source.StylesCss,
            source.IsDocument ? source.DocumentJson : null, source.Digest);
    }

    private static ProfileRevision Create(Guid id, Profile profile, ProfileRevision? parent, RevisionOrigin origin, Guid createdBy, DateTimeOffset createdAt,
        string schemaVersion, string runtimeVersion, string policyVersion, string entryPoint, string authoring,
        string profileTsx, string stylesCss, string? documentJson, string sourceDigest)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(createdBy, Guid.Empty);
        if (parent is not null && parent.ProfileId != profile.Id)
        {
            throw new RevisionRejectedException("REVISION_PARENT_NOT_FOUND", "parentRevisionId must reference a revision of the same profile.");
        }

        if (origin == RevisionOrigin.Repair && parent is null)
        {
            throw new RevisionRejectedException("REVISION_PARENT_REQUIRED", "A repair revision must reference the revision it repairs.");
        }

        // PostgreSQL timestamptz keeps microseconds; truncating here keeps responses identical to later reads.
        var utc = createdAt.ToUniversalTime();
        var truncated = new DateTimeOffset(utc.Ticks - (utc.Ticks % 10), TimeSpan.Zero);
        return new ProfileRevision(id, profile.Id, parent?.Id, origin, createdBy, truncated,
            schemaVersion, runtimeVersion, policyVersion, entryPoint, authoring, profileTsx, stylesCss, documentJson, sourceDigest);
    }

    public SourceBundle ToSourceBundle() =>
        SourceBundle.Create(SchemaVersion, RuntimeVersion, PolicyVersion, EntryPoint, ProfileTsx, StylesCss);

    public SourceBundleV2 ToSourceBundleV2() => IsDocument
        ? SourceBundleV2.CreateDocument(DocumentJson ?? string.Empty)
        : SourceBundleV2.CreateCode(ProfileTsx, StylesCss);
}
