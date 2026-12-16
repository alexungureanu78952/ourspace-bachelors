using System.Security.Cryptography;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record AvatarJobResponse(
    Guid JobId, string Status, string? AssetId, string? FailureReason);

public sealed record AvatarClaim(
    Guid JobId, long FencingToken, DateTimeOffset LeaseExpiresAt, string OriginalBase64);

public sealed record AvatarAssetContent(byte[] Bytes, string ContentType, string Sha256, DateTimeOffset CreatedAt);

public sealed class AvatarMaintenanceSettings
{
    /// <summary>How long an unreferenced asset is retained before garbage collection.</summary>
    public int RetentionHours { get; set; } = 24;

    /// <summary>How often the background collector runs.</summary>
    public int IntervalMinutes { get; set; } = 60;
}

/// <summary>
/// Owner upload and bounded-worker protocol for profile pictures. Uploads are stored as jobs; image decoding and
/// re-encoding happen in the separate asset worker, never in the API request path.
/// </summary>
public sealed class AvatarOperations(
    IProfileStore profiles, IAvatarStore avatars, ICurrentUser currentUser,
    IAccountEligibilityService eligibility, TimeProvider clock)
{
    public const int MaxOriginalBytes = AvatarJob.MaxOriginalBytes;
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(120);
    private readonly ProfileAccess access = new(currentUser, profiles, eligibility);

    public async Task<AvatarJobResponse?> UploadAsync(
        Guid profileId, byte[] bytes, CancellationToken cancellationToken)
    {
        var (userId, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var job = AvatarJob.Create(Guid.NewGuid(), profile.Id, userId, bytes, clock.GetUtcNow());
        await avatars.AddJobAsync(job, cancellationToken);
        return ToResponse(job);
    }

    public async Task<AvatarJobResponse?> GetStatusAsync(
        Guid profileId, Guid jobId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var job = await avatars.FindJobAsync(jobId, cancellationToken);
        return job is null || job.ProfileId != profile.Id ? null : ToResponse(job);
    }

    public async Task<AvatarClaim?> ClaimAsync(CancellationToken cancellationToken)
    {
        var job = await avatars.ClaimNextAsync(clock.GetUtcNow(), Lease, cancellationToken);
        if (job is null) return null;
        return new AvatarClaim(
            job.Id, job.FencingToken, job.LeaseExpiresAt!.Value, Convert.ToBase64String(job.OriginalBytes));
    }

    public async Task HeartbeatAsync(Guid jobId, long fencingToken, CancellationToken cancellationToken)
    {
        var job = await avatars.FindJobAsync(jobId, cancellationToken)
            ?? throw new StaleAvatarLeaseException();
        job.Heartbeat(fencingToken, clock.GetUtcNow(), Lease);
        await avatars.SaveAsync(job, null, cancellationToken);
    }

    public async Task<AvatarJobResponse> CompleteAsync(
        Guid jobId, long fencingToken, bool succeeded, string? webpBase64, int? width, int? height,
        string? sha256, string? reason, CancellationToken cancellationToken)
    {
        var job = await avatars.FindJobAsync(jobId, cancellationToken)
            ?? throw new StaleAvatarLeaseException();
        var now = clock.GetUtcNow();
        if (!succeeded)
        {
            job.Fail(fencingToken, reason ?? "The image could not be processed.", now);
            await avatars.SaveAsync(job, null, cancellationToken);
            return ToResponse(job);
        }

        if (webpBase64 is null || width is null || height is null || sha256 is null)
            throw new InvalidWorkerResultException("A successful avatar report must include the image and dimensions.");
        try
        {
            var bytes = Convert.FromBase64String(webpBase64);
            var digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (!string.Equals(digest, sha256, StringComparison.Ordinal))
                throw new ProfileValidationException("The processed avatar digest does not match its bytes.");
            var asset = ProfileAsset.Create(Guid.NewGuid(), job, bytes, digest, width.Value, height.Value, now);
            job.Complete(fencingToken, asset.Id, now);
            await avatars.SaveAsync(job, asset, cancellationToken);
            return ToResponse(job);
        }
        catch (Exception exception) when (exception is FormatException or ProfileValidationException)
        {
            job.Fail(fencingToken, exception.Message, now);
            await avatars.SaveAsync(job, null, cancellationToken);
            throw new InvalidWorkerResultException(exception.Message);
        }
    }

    /// <summary>Administrator-triggered garbage collection using the configured retention.</summary>
    public async Task<int> CollectGarbageAsync(
        int retentionHours, CancellationToken cancellationToken)
    {
        await access.RequireUserAsync(cancellationToken);
        if (!currentUser.IsInRole(ModerationOperations.AdministratorRole))
            throw new ModerationForbiddenException();
        if (retentionHours is < 1 or > 8760)
            throw new ModerationStateException("Avatar retention must be between 1 and 8760 hours.");
        return await avatars.CollectGarbageAsync(clock.GetUtcNow().AddHours(-retentionHours), cancellationToken);
    }

    public Task<AvatarAssetContent?> FindAssetAsync(Guid assetId, CancellationToken cancellationToken) =>
        FindAssetCoreAsync(assetId, cancellationToken);

    private async Task<AvatarAssetContent?> FindAssetCoreAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var asset = await avatars.FindAssetAsync(assetId, cancellationToken);
        return asset is null
            ? null
            : new AvatarAssetContent(asset.Bytes, asset.ContentType, asset.Sha256, asset.CreatedAt);
    }

    private static AvatarJobResponse ToResponse(AvatarJob job) => new(
        job.Id,
        job.Status switch
        {
            AvatarJobStatus.Queued => "queued",
            AvatarJobStatus.Processing => "processing",
            AvatarJobStatus.Completed => "completed",
            AvatarJobStatus.Failed => "failed",
            _ => "unknown",
        },
        job.AssetId?.ToString("N"),
        job.FailureReason);
}
