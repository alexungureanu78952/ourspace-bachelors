using System.Globalization;
using System.Text;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record SourceManifestDto(string SchemaVersion, string RuntimeVersion, string PolicyVersion, string EntryPoint, string Authoring);

public sealed record SourceBundleDto(SourceManifestDto Manifest, IReadOnlyDictionary<string, string> Files);

public sealed record RevisionSummary(Guid Id, Guid ProfileId, Guid? ParentRevisionId, string Origin, string SourceDigest, Guid CreatedBy, DateTimeOffset CreatedAt);

public sealed record RevisionResponse(Guid Id, Guid ProfileId, Guid? ParentRevisionId, string Origin, string SourceDigest, Guid CreatedBy, DateTimeOffset CreatedAt, SourceBundleDto Source);

public sealed record RevisionPage(IReadOnlyList<RevisionSummary> Items, string? NextCursor);

public sealed class InvalidCursorException() : Exception("The cursor is not valid for this listing.");

public sealed class RevisionOperations(
    IProfileStore profiles, IRevisionStore revisions, ICurrentUser currentUser,
    IAccountEligibilityService eligibility, TimeProvider clock)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;
    private const string CursorPrefix = "r1:";

    private readonly ProfileAccess access = new(currentUser, profiles, eligibility);

    /// <summary>Appends a manual revision. Returns null when the profile is not visible to the caller.</summary>
    public async Task<RevisionResponse?> CreateManualAsync(Guid profileId, Guid? parentRevisionId, SourceManifestDto manifest, string profileTsx, string stylesCss, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return await CreateAsync(profileId, parentRevisionId,
            () => SourceBundle.Create(manifest.SchemaVersion, manifest.RuntimeVersion, manifest.PolicyVersion, manifest.EntryPoint, profileTsx, stylesCss),
            cancellationToken);
    }

    /// <summary>Appends a profile-source-v2 revision: a profile document or an ejected code bundle.</summary>
    public async Task<RevisionResponse?> CreateV2Async(Guid profileId, Guid? parentRevisionId, SourceBundleV2 source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return await CreateAsync(profileId, parentRevisionId, () => source, cancellationToken);
    }

    private async Task<RevisionResponse?> CreateAsync(Guid profileId, Guid? parentRevisionId, Func<object> createSource, CancellationToken cancellationToken)
    {
        var (userId, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var source = createSource();
        ProfileRevision? parent = null;
        if (parentRevisionId is { } parentId)
        {
            parent = await revisions.FindAsync(profile.Id, parentId, cancellationToken)
                ?? throw new RevisionRejectedException("REVISION_PARENT_NOT_FOUND", "parentRevisionId must reference a revision of the same profile.");
        }

        var revision = source switch
        {
            SourceBundle v1 => ProfileRevision.Create(Guid.NewGuid(), profile, parent, RevisionOrigin.Manual, userId, clock.GetUtcNow(), v1),
            SourceBundleV2 v2 => ProfileRevision.Create(Guid.NewGuid(), profile, parent, RevisionOrigin.Manual, userId, clock.GetUtcNow(), v2),
            _ => throw new InvalidOperationException("Unsupported source bundle."),
        };
        await revisions.AddAsync(revision, cancellationToken);
        return ToResponse(revision);
    }

    public async Task<RevisionResponse?> GetAsync(Guid profileId, Guid revisionId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var revision = await revisions.FindAsync(profile.Id, revisionId, cancellationToken);
        return revision is null ? null : ToResponse(revision);
    }

    public async Task<RevisionPage?> ListAsync(Guid profileId, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;

        var size = Math.Clamp(limit ?? DefaultPageSize, 1, MaxPageSize);
        var before = cursor is null ? (long?)null : DecodeCursor(cursor);
        var page = await revisions.ListAsync(profile.Id, before, size + 1, cancellationToken);
        var items = page.Take(size).Select(ToSummary).ToList();
        var next = page.Count > size ? EncodeCursor(page[size - 1].Sequence) : null;
        return new RevisionPage(items, next);
    }

    private static string EncodeCursor(long sequence) =>
        Convert.ToBase64String(Encoding.ASCII.GetBytes(CursorPrefix + sequence.ToString(CultureInfo.InvariantCulture)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static long DecodeCursor(string cursor)
    {
        try
        {
            var base64 = cursor.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
            var text = Encoding.ASCII.GetString(Convert.FromBase64String(base64));
            if (text.StartsWith(CursorPrefix, StringComparison.Ordinal) &&
                long.TryParse(text.AsSpan(CursorPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var sequence) && sequence > 0)
            {
                return sequence;
            }
        }
        catch (FormatException)
        {
        }

        throw new InvalidCursorException();
    }

    private static string OriginName(RevisionOrigin origin) => origin switch
    {
        RevisionOrigin.Manual => "manual",
        RevisionOrigin.Ai => "ai",
        RevisionOrigin.Repair => "repair",
        _ => throw new ArgumentOutOfRangeException(nameof(origin)),
    };

    private static RevisionSummary ToSummary(ProfileRevision revision) =>
        new(revision.Id, revision.ProfileId, revision.ParentRevisionId, OriginName(revision.Origin), revision.SourceDigest, revision.CreatedBy, revision.CreatedAt);

    internal static SourceBundleDto ToSourceDto(ProfileRevision revision) => new(
        new SourceManifestDto(revision.SchemaVersion, revision.RuntimeVersion, revision.PolicyVersion, revision.EntryPoint, revision.Authoring),
        revision.IsDocument
            ? new Dictionary<string, string> { [SourceBundleV2.ProfileJsonFile] = revision.DocumentJson ?? string.Empty }
            : new Dictionary<string, string>
            {
                [SourceBundle.ProfileFile] = revision.ProfileTsx,
                [SourceBundle.StylesFile] = revision.StylesCss,
            });

    private static RevisionResponse ToResponse(ProfileRevision revision) =>
        new(revision.Id, revision.ProfileId, revision.ParentRevisionId, OriginName(revision.Origin), revision.SourceDigest, revision.CreatedBy, revision.CreatedAt,
            ToSourceDto(revision));
}
