using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;
using Xunit;

namespace OurSpace.Profiles.UnitTests;

public sealed class RevisionTests
{
    private static readonly SourceManifestDto Manifest = new(SourceBundle.SchemaVersionV1, SourceBundle.RuntimeVersionV1, SourceBundle.PolicyVersionV1, SourceBundle.EntryPointV1, SourceBundleV2.AuthoringCode);
    private const string Tsx = "export default function Profile({ data }) {\n  return <main className=\"profile\"><h1>{data.displayName}</h1></main>;\n}\n";
    private const string Css = ".profile { color: #222; }\n";

    [Fact]
    public void DigestMatchesRuntimeCanonicalJson()
    {
        // Reference value computed with sha256(canonicalJson(bundle)) from runtime/artifacts/src/assemble.ts.
        // The text covers quoting, control characters, non-ASCII and a surrogate pair.
        var bundle = SourceBundle.Create(Manifest.SchemaVersion, Manifest.RuntimeVersion, Manifest.PolicyVersion, Manifest.EntryPoint,
            "export default function Profile({ data }) {\n  return <main className=\"profile\">\t<h1>{data.displayName}</h1> \"Ăîș\" \u0001 \\ 😀</main>;\n}\n",
            ".profile { color: #222; }\r\n");
        Assert.Equal("4711fbcbee399100fd8d4ae07a4703edb26ac92b58fbe10a41d2b05f36df48aa", bundle.Digest);
    }

    [Theory]
    [InlineData("profile-source-v2", SourceBundle.RuntimeVersionV1, SourceBundle.PolicyVersionV1, SourceBundle.EntryPointV1, "SOURCE_UNSUPPORTED_VERSION")]
    [InlineData(SourceBundle.SchemaVersionV1, "profile-runtime-latest", SourceBundle.PolicyVersionV1, SourceBundle.EntryPointV1, "SOURCE_UNSUPPORTED_VERSION")]
    [InlineData(SourceBundle.SchemaVersionV1, SourceBundle.RuntimeVersionV1, "profile-policy-v0", SourceBundle.EntryPointV1, "SOURCE_UNSUPPORTED_VERSION")]
    [InlineData(SourceBundle.SchemaVersionV1, SourceBundle.RuntimeVersionV1, SourceBundle.PolicyVersionV1, "index.tsx", "SOURCE_ENTRY_POINT")]
    public void UnsupportedManifestIsRejected(string schema, string runtime, string policy, string entry, string code)
    {
        var error = Assert.Throws<RevisionRejectedException>(() => SourceBundle.Create(schema, runtime, policy, entry, Tsx, Css));
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public void FileAndBundleLimitsAreEnforced()
    {
        Assert.Equal("SOURCE_FILE_TOO_LARGE", Reject(new string('a', SourceBundle.MaxProfileTsxLength + 1), Css));
        Assert.Equal("SOURCE_FILE_TOO_LARGE", Reject(Tsx, new string('a', SourceBundle.MaxStylesCssLength + 1)));
        _ = SourceBundle.Create(Manifest.SchemaVersion, Manifest.RuntimeVersion, Manifest.PolicyVersion, Manifest.EntryPoint,
            new string('a', SourceBundle.MaxProfileTsxLength), new string('a', SourceBundle.MaxStylesCssLength));
        // Each control character serializes as six bytes, so the canonical bundle exceeds 64 KiB within the character limits.
        Assert.Equal("SOURCE_BUNDLE_TOO_LARGE", Reject(new string('\u0001', SourceBundle.MaxProfileTsxLength), Css));
    }

    [Fact]
    public void LoneSurrogatesAreRejected()
    {
        Assert.Equal("SOURCE_INVALID_TEXT", Reject("\uD83D x", Css));
        Assert.Equal("SOURCE_INVALID_TEXT", Reject(Tsx, "x \uDE00"));
    }

    [Fact]
    public async Task OwnerAppendsRevisionsWithParents()
    {
        var (operations, profile, _) = await SetupAsync();
        var first = await operations.CreateManualAsync(profile.Id, null, Manifest, Tsx, Css, CancellationToken.None);
        Assert.NotNull(first);
        Assert.Equal("manual", first.Origin);
        Assert.Equal(profile.OwnerId, first.CreatedBy);
        Assert.Equal(Tsx, first.Source.Files[SourceBundle.ProfileFile]);

        var second = await operations.CreateManualAsync(profile.Id, first.Id, Manifest, Tsx, ".profile { color: #333; }", CancellationToken.None);
        Assert.NotNull(second);
        Assert.Equal(first.Id, second.ParentRevisionId);
        Assert.NotEqual(first.SourceDigest, second.SourceDigest);
    }

    [Fact]
    public async Task NonOwnerSeesNothingAndCannotAppend()
    {
        var (operations, profile, revisions) = await SetupAsync();
        var created = await operations.CreateManualAsync(profile.Id, null, Manifest, Tsx, Css, CancellationToken.None);
        Assert.NotNull(created);

        var stranger = new RevisionOperations(revisions.Profiles, revisions, new FakeUser(Guid.NewGuid()), new FakeAccountEligibility(), TimeProvider.System);
        Assert.Null(await stranger.CreateManualAsync(profile.Id, null, Manifest, Tsx, Css, CancellationToken.None));
        Assert.Null(await stranger.GetAsync(profile.Id, created.Id, CancellationToken.None));
        Assert.Null(await stranger.ListAsync(profile.Id, null, null, CancellationToken.None));
        Assert.Single(revisions.Items);
    }

    [Fact]
    public async Task AnonymousCallerIsRejectedBeforeValidation()
    {
        var (_, profile, revisions) = await SetupAsync();
        var anonymous = new RevisionOperations(revisions.Profiles, revisions, new FakeUser(null), new FakeAccountEligibility(), TimeProvider.System);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            anonymous.CreateManualAsync(profile.Id, null, Manifest with { SchemaVersion = "bogus" }, Tsx, Css, CancellationToken.None));
    }

    [Fact]
    public async Task ParentFromAnotherProfileIsRejected()
    {
        var (operations, profile, revisions) = await SetupAsync();
        var otherOwner = Guid.NewGuid();
        var otherProfile = Profile.Create(Guid.NewGuid(), otherOwner, "Other", string.Empty, DateTimeOffset.UtcNow);
        await revisions.Profiles.AddAsync(otherProfile, CancellationToken.None);
        var other = new RevisionOperations(revisions.Profiles, revisions, new FakeUser(otherOwner), new FakeAccountEligibility(), TimeProvider.System);
        var foreign = await other.CreateManualAsync(otherProfile.Id, null, Manifest, Tsx, Css, CancellationToken.None);
        Assert.NotNull(foreign);

        var error = await Assert.ThrowsAsync<RevisionRejectedException>(() =>
            operations.CreateManualAsync(profile.Id, foreign.Id, Manifest, Tsx, Css, CancellationToken.None));
        Assert.Equal("REVISION_PARENT_NOT_FOUND", error.Code);
    }

    [Fact]
    public void RepairRequiresParent()
    {
        var profile = Profile.Create(Guid.NewGuid(), Guid.NewGuid(), "Alex", string.Empty, DateTimeOffset.UtcNow);
        var source = SourceBundle.Create(Manifest.SchemaVersion, Manifest.RuntimeVersion, Manifest.PolicyVersion, Manifest.EntryPoint, Tsx, Css);
        var error = Assert.Throws<RevisionRejectedException>(() =>
            ProfileRevision.Create(Guid.NewGuid(), profile, null, RevisionOrigin.Repair, profile.OwnerId, DateTimeOffset.UtcNow, source));
        Assert.Equal("REVISION_PARENT_REQUIRED", error.Code);
    }

    [Fact]
    public async Task ListingPagesNewestFirstWithOpaqueCursor()
    {
        var (operations, profile, _) = await SetupAsync();
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            var revision = await operations.CreateManualAsync(profile.Id, null, Manifest, Tsx, $".p{i} {{ color: #222; }}", CancellationToken.None);
            ids.Add(revision!.Id);
        }

        var first = await operations.ListAsync(profile.Id, null, 2, CancellationToken.None);
        Assert.NotNull(first);
        Assert.Equal([ids[4], ids[3]], first.Items.Select(r => r.Id));
        Assert.NotNull(first.NextCursor);
        var second = await operations.ListAsync(profile.Id, first.NextCursor, 2, CancellationToken.None);
        Assert.Equal([ids[2], ids[1]], second!.Items.Select(r => r.Id));
        var last = await operations.ListAsync(profile.Id, second.NextCursor, 2, CancellationToken.None);
        Assert.Equal([ids[0]], last!.Items.Select(r => r.Id));
        Assert.Null(last.NextCursor);

        await Assert.ThrowsAsync<InvalidCursorException>(() => operations.ListAsync(profile.Id, "not-a-cursor", null, CancellationToken.None));
    }

    private static string Reject(string tsx, string css) =>
        Assert.Throws<RevisionRejectedException>(() =>
            SourceBundle.Create(Manifest.SchemaVersion, Manifest.RuntimeVersion, Manifest.PolicyVersion, Manifest.EntryPoint, tsx, css)).Code;

    private static async Task<(RevisionOperations Operations, Profile Profile, MemoryRevisions Revisions)> SetupAsync()
    {
        var owner = Guid.NewGuid();
        var revisions = new MemoryRevisions();
        var profile = Profile.Create(Guid.NewGuid(), owner, "Alex", string.Empty, DateTimeOffset.UtcNow);
        await revisions.Profiles.AddAsync(profile, CancellationToken.None);
        return (new RevisionOperations(revisions.Profiles, revisions, new FakeUser(owner), new FakeAccountEligibility(), TimeProvider.System), profile, revisions);
    }

    private sealed record FakeUser(Guid? UserId, long? AccountVersion = 1) : ICurrentUser
    {
        public bool IsInRole(string role) => false;
    }

    private sealed class MemoryProfiles : IProfileStore
    {
        private readonly List<Profile> items = [];

        public Task AddAsync(Profile profile, CancellationToken cancellationToken)
        {
            items.Add(profile);
            return Task.CompletedTask;
        }

        public Task<Profile?> FindAsync(Guid profileId, CancellationToken cancellationToken) =>
            Task.FromResult(items.SingleOrDefault(p => p.Id == profileId));

        public Task<Profile?> FindByOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
            Task.FromResult(items.SingleOrDefault(p => p.OwnerId == ownerId));

        public Task<Profile?> FindByHandleAsync(string handle, CancellationToken cancellationToken) =>
            Task.FromResult(items.SingleOrDefault(p => p.Handle == handle));

        public Task UpdateAsync(Profile profile, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveHandleChangeAsync(
            Profile profile, string previousHandle, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task UpdateContentAsync(Profile profile, int expectedVersion, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class MemoryRevisions : IRevisionStore
    {
        public MemoryProfiles Profiles { get; } = new();
        public List<(long Sequence, ProfileRevision Revision)> Items { get; } = [];

        public Task AddAsync(ProfileRevision revision, CancellationToken cancellationToken)
        {
            // Mirrors the store-assigned identity column.
            typeof(ProfileRevision).GetProperty(nameof(ProfileRevision.Sequence))!.SetValue(revision, Items.Count + 1L);
            Items.Add((Items.Count + 1L, revision));
            return Task.CompletedTask;
        }

        public Task<ProfileRevision?> FindAsync(Guid profileId, Guid revisionId, CancellationToken cancellationToken) =>
            Task.FromResult(Items.Select(i => i.Revision).SingleOrDefault(r => r.Id == revisionId && r.ProfileId == profileId));

        public Task<IReadOnlyList<ProfileRevision>> ListAsync(Guid profileId, long? beforeSequence, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProfileRevision>>(Items
                .Where(i => i.Revision.ProfileId == profileId && (beforeSequence is null || i.Sequence < beforeSequence))
                .OrderByDescending(i => i.Sequence).Take(limit).Select(i => i.Revision).ToList());
    }
}
