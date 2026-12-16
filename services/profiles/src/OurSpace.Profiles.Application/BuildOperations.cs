using System.Security.Cryptography;
using System.Text.Json;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record BuildDiagnostic(string Code, string Severity, string Message, string Path, string? Recommendation);

public sealed record BuildAttemptSummary(int AttemptNumber, string? Outcome, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt);

public sealed record BuildJobResponse(
    Guid Id, Guid ProfileId, Guid RevisionId, string Status, int AttemptCount, int MaxAttempts, bool CancellationRequested,
    Guid? ArtifactId, IReadOnlyList<BuildDiagnostic> Diagnostics, IReadOnlyList<BuildAttemptSummary> Attempts,
    DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);

public sealed record PreviewSessionResponse(string Token, DateTimeOffset ExpiresAt);

/// <summary>A preview capability, or the render job that must finish before one can be issued.</summary>
public sealed record PreviewSessionResult(PreviewSessionResponse? Session, BuildJobResponse? RenderJob);

public sealed record PreviewContent(string Html, IReadOnlyDictionary<string, string> Headers);

/// <summary>The owner's latest successfully built page, reachable through a short-lived preview capability.</summary>
public sealed record CurrentPageResponse(Guid ArtifactId, Guid RevisionId, DateTimeOffset BuiltAt, string Token, DateTimeOffset ExpiresAt);

/// <summary>Creator-facing build, cancellation and preview operations. Ownership always resolves through <see cref="ProfileAccess"/>.</summary>
public sealed class BuildOperations(
    IProfileStore profiles, IRevisionStore revisions, IBuildStore builds, ICurrentUser currentUser,
    IAccountEligibilityService eligibility, TimeProvider clock, ArtifactRenditionPlanner renditions)
{
    private readonly ProfileAccess access = new(currentUser, profiles, eligibility);

    public async Task<BuildJobResponse?> ScheduleAsync(Guid profileId, Guid revisionId, CancellationToken cancellationToken)
    {
        var (userId, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var revision = await revisions.FindAsync(profile.Id, revisionId, cancellationToken);
        if (revision is null) return null;

        var job = BuildJob.Schedule(Guid.NewGuid(), revision, userId, DataSnapshot(profile, revision.SchemaVersion), clock.GetUtcNow(),
            contentVersion: profile.ContentVersion);
        await builds.AddJobAsync(job, cancellationToken);
        return ToResponse(job);
    }

    public async Task<BuildJobResponse?> GetAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await FindOwnedJobAsync(jobId, cancellationToken);
        return job is null ? null : ToResponse(job);
    }

    public async Task<BuildJobResponse?> CancelAsync(Guid jobId, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var job = await FindOwnedJobAsync(jobId, cancellationToken);
            if (job is null) return null;
            job.RequestCancellation(clock.GetUtcNow());
            try
            {
                await builds.SaveAsync(job, null, cancellationToken);
                return ToResponse(job);
            }
            catch (ConcurrentUpdateException) when (attempt < 2)
            {
                // A worker heartbeat or completion won the race; re-read and apply the request again.
            }
        }
    }

    public async Task<PreviewSessionResult?> CreatePreviewAsync(Guid artifactId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var artifact = await builds.FindArtifactAsync(artifactId, cancellationToken);
        if (artifact is null) return null;
        var profile = await access.FindOwnedForUserAsync(userId, artifact.ProfileId, cancellationToken);
        if (profile is null) return null;

        if (artifact.IsPurged)
        {
            var job = await renditions.ScheduleAsync(profile, profile.OwnerId, artifact, cancellationToken);
            return job is null ? null : new PreviewSessionResult(null, ToResponse(job));
        }

        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var session = PreviewSession.Create(Guid.NewGuid(), artifact, userId, CanonicalJson.Sha256Hex(token), clock.GetUtcNow());
        await builds.AddPreviewSessionAsync(session, cancellationToken);
        return new PreviewSessionResult(new PreviewSessionResponse(token, session.ExpiresAt), null);
    }

    /// <summary>
    /// Resolves the latest successfully built artifact through the ownership check and issues a fresh preview
    /// capability. The artifact itself is still served only by the separate content origin.
    /// </summary>
    public async Task<CurrentPageResponse?> GetCurrentPageAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var profile = await access.FindOwnedForUserAsync(userId, profileId, cancellationToken);
        if (profile is null) return null;
        var artifact = await builds.FindLatestArtifactAsync(profile.Id, cancellationToken);
        if (artifact is null || artifact.IsPurged) return null;

        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var session = PreviewSession.Create(Guid.NewGuid(), artifact, userId, CanonicalJson.Sha256Hex(token), clock.GetUtcNow());
        await builds.AddPreviewSessionAsync(session, cancellationToken);
        return new CurrentPageResponse(artifact.Id, artifact.RevisionId, artifact.CreatedAt, token, session.ExpiresAt);
    }

    /// <summary>Anonymous by design: the unguessable, expiring token is the authorization, and no credential reaches the artifact.</summary>
    public async Task<PreviewContent?> OpenPreviewAsync(string token, CancellationToken cancellationToken)
    {
        if (token.Length is < 40 or > 64 || !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) return null;
        var found = await builds.FindPreviewAsync(CanonicalJson.Sha256Hex(token), cancellationToken);
        if (found is not { } preview || preview.Artifact.IsPurged || !preview.Session.IsValidAt(clock.GetUtcNow())) return null;
        var headers = JsonSerializer.Deserialize<Dictionary<string, string>>(preview.Artifact.Headers) ?? [];
        return new PreviewContent(preview.Artifact.Html, headers);
    }

    internal static string DataSnapshot(Profile profile, string sourceSchemaVersion) =>
        sourceSchemaVersion == SourceBundleV2.SchemaVersionV2
            ? profile.GetContent().Serialize()
            : JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["schemaVersion"] = "profile-data-v1",
                ["displayName"] = profile.DisplayName,
                ["bio"] = profile.Bio,
                ["sections"] = Array.Empty<object>(),
            });

    private async Task<BuildJob?> FindOwnedJobAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var job = await builds.FindJobAsync(jobId, cancellationToken);
        if (job is null) return null;
        var profile = await access.FindOwnedForUserAsync(userId, job.ProfileId, cancellationToken);
        return profile is null ? null : job;
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static BuildJobResponse ToResponse(BuildJob job) => new(
        job.Id, job.ProfileId, job.RevisionId, job.Status.ToString().ToLowerInvariant(), job.AttemptCount, job.MaxAttempts,
        job.CancellationRequested, job.ArtifactId, JsonSerializer.Deserialize<List<BuildDiagnostic>>(job.Diagnostics, Json) ?? [],
        job.Attempts.OrderBy(a => a.AttemptNumber).Select(a => new BuildAttemptSummary(a.AttemptNumber, a.Outcome, a.StartedAt, a.FinishedAt)).ToList(),
        job.CreatedAt, job.CompletedAt);

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}
