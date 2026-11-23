namespace OurSpace.Profiles.Domain;

public enum AvatarJobStatus
{
    Queued,
    Processing,
    Completed,
    Failed,
}

/// <summary>
/// A bounded avatar processing job. The original upload is kept only until a worker produces the immutable WebP asset
/// (or the job exhausts its attempts), so the API never decodes or re-encodes image bytes.
/// </summary>
public sealed class AvatarJob
{
    public const int MaxOriginalBytes = 5 * 1024 * 1024;
    public const int MaxAttempts = 3;
    public const int MaxFailureLength = 1000;

    private AvatarJob() { }

    public Guid Id { get; private set; }
    public Guid ProfileId { get; private set; }
    public Guid OwnerId { get; private set; }
    public AvatarJobStatus Status { get; private set; }
    public byte[] OriginalBytes { get; private set; } = [];
    public int AttemptCount { get; private set; }
    public long FencingToken { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }
    public Guid? AssetId { get; private set; }
    public string? FailureReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static AvatarJob Create(
        Guid id, Guid profileId, Guid ownerId, byte[] originalBytes, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(profileId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(ownerId, Guid.Empty);
        if (originalBytes.Length is 0 or > MaxOriginalBytes)
            throw new ProfileValidationException(
                $"Avatar uploads must be 1-{MaxOriginalBytes} bytes.");
        var utc = now.ToUniversalTime();
        return new AvatarJob
        {
            Id = id,
            ProfileId = profileId,
            OwnerId = ownerId,
            Status = AvatarJobStatus.Queued,
            OriginalBytes = originalBytes,
            CreatedAt = utc,
            UpdatedAt = utc,
        };
    }

    public bool IsClaimable(DateTimeOffset now) =>
        AttemptCount < MaxAttempts &&
        (Status == AvatarJobStatus.Queued ||
         (Status == AvatarJobStatus.Processing && LeaseExpiresAt is { } lease && lease <= now));

    public void Claim(long fencingToken, DateTimeOffset now, TimeSpan lease)
    {
        if (!IsClaimable(now)) throw new InvalidOperationException("The avatar job cannot be claimed.");
        Status = AvatarJobStatus.Processing;
        FencingToken = fencingToken;
        LeaseExpiresAt = now.ToUniversalTime() + lease;
        AttemptCount++;
        UpdatedAt = now.ToUniversalTime();
    }

    public void Heartbeat(long fencingToken, DateTimeOffset now, TimeSpan lease)
    {
        RequireLease(fencingToken);
        LeaseExpiresAt = now.ToUniversalTime() + lease;
        UpdatedAt = now.ToUniversalTime();
    }

    public void Complete(long fencingToken, Guid assetId, DateTimeOffset now)
    {
        RequireLease(fencingToken);
        ArgumentOutOfRangeException.ThrowIfEqual(assetId, Guid.Empty);
        Status = AvatarJobStatus.Completed;
        AssetId = assetId;
        LeaseExpiresAt = null;
        FailureReason = null;
        OriginalBytes = [];
        UpdatedAt = now.ToUniversalTime();
    }

    public void Fail(long fencingToken, string reason, DateTimeOffset now)
    {
        RequireLease(fencingToken);
        FailureReason = Clip(reason, MaxFailureLength);
        LeaseExpiresAt = null;
        if (AttemptCount >= MaxAttempts)
        {
            Status = AvatarJobStatus.Failed;
            OriginalBytes = [];
        }
        else
        {
            Status = AvatarJobStatus.Queued;
        }

        UpdatedAt = now.ToUniversalTime();
    }

    private void RequireLease(long fencingToken)
    {
        if (FencingToken != fencingToken || LeaseExpiresAt is null)
            throw new StaleAvatarLeaseException();
    }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];
}

public sealed class StaleAvatarLeaseException() : Exception("The avatar lease is no longer held.");

/// <summary>
/// Immutable, metadata-stripped WebP produced by the bounded asset worker. The ID is an unguessable capability used
/// by published artifacts.
/// </summary>
public sealed class ProfileAsset
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxDimension = 512;

    private ProfileAsset() { }

    public Guid Id { get; private set; }
    public Guid ProfileId { get; private set; }
    public Guid OwnerId { get; private set; }
    public string ContentType { get; private set; } = "image/webp";
    public byte[] Bytes { get; private set; } = [];
    public string Sha256 { get; private set; } = string.Empty;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ProfileAsset Create(
        Guid id, AvatarJob job, byte[] bytes, string sha256, int width, int height, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentNullException.ThrowIfNull(job);
        if (bytes.Length is 0 or > MaxBytes)
            throw new ProfileValidationException(
                $"Processed avatars must be 1-{MaxBytes} bytes.");
        if (sha256.Length != 64 || !sha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            throw new ProfileValidationException("The processed avatar digest is invalid.");
        if (width is < 1 or > MaxDimension || height is < 1 or > MaxDimension)
            throw new ProfileValidationException(
                $"Processed avatars must be at most {MaxDimension}x{MaxDimension} pixels.");
        if (bytes.Length < 12 ||
            bytes[0] != (byte)'R' || bytes[1] != (byte)'I' || bytes[2] != (byte)'F' || bytes[3] != (byte)'F' ||
            bytes[8] != (byte)'W' || bytes[9] != (byte)'E' || bytes[10] != (byte)'B' || bytes[11] != (byte)'P')
        {
            throw new ProfileValidationException("The processed avatar is not a WebP image.");
        }

        return new ProfileAsset
        {
            Id = id,
            ProfileId = job.ProfileId,
            OwnerId = job.OwnerId,
            Bytes = bytes,
            Sha256 = sha256,
            Width = width,
            Height = height,
            CreatedAt = now.ToUniversalTime(),
        };
    }
}
