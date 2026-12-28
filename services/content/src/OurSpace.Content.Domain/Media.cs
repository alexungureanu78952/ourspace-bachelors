using System.Security.Cryptography;

namespace OurSpace.Content.Domain;

public enum MediaKind
{
    Image,
    Audio,
    Video,
}

public enum MediaStatus
{
    Queued,
    Processing,
    Ready,
    Failed,
}

public static class MediaPolicy
{
    public const int MaxAltLength = 300;

    private static readonly Dictionary<string, MediaKind> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = MediaKind.Image,
        ["image/png"] = MediaKind.Image,
        ["image/webp"] = MediaKind.Image,
        ["audio/mpeg"] = MediaKind.Audio,
        ["audio/ogg"] = MediaKind.Audio,
        ["audio/mp4"] = MediaKind.Audio,
        ["audio/x-m4a"] = MediaKind.Audio,
        ["audio/aac"] = MediaKind.Audio,
        ["video/mp4"] = MediaKind.Video,
        ["video/webm"] = MediaKind.Video,
    };

    public static bool TryResolveKind(string? contentType, out MediaKind kind) =>
        ContentTypes.TryGetValue(contentType?.Trim() ?? string.Empty, out kind);

    public static string KindName(MediaKind kind) => kind switch
    {
        MediaKind.Image => "image",
        MediaKind.Audio => "audio",
        MediaKind.Video => "video",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static bool TryParseKind(string? value, out MediaKind kind)
    {
        switch (value)
        {
            case "image":
                kind = MediaKind.Image;
                return true;
            case "audio":
                kind = MediaKind.Audio;
                return true;
            case "video":
                kind = MediaKind.Video;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    public static int MaxInputBytes(MediaKind kind) => kind switch
    {
        MediaKind.Image => 5 * 1024 * 1024,
        MediaKind.Audio => 10 * 1024 * 1024,
        MediaKind.Video => 50 * 1024 * 1024,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string StatusName(MediaStatus status) => status switch
    {
        MediaStatus.Queued => "queued",
        MediaStatus.Processing => "processing",
        MediaStatus.Ready => "ready",
        MediaStatus.Failed => "failed",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
}

public sealed record MediaVariantRule(
    string Name, string ContentType, int MaxBytes, int? MaxDimension, int? MinDurationMs, int? MaxDurationMs)

{
    public static IReadOnlyList<MediaVariantRule> For(MediaKind kind) => kind switch
    {
        MediaKind.Image =>
        [
            new("full", "image/webp", 4 * 1024 * 1024, 2048, null, null),
            new("thumb", "image/webp", 512 * 1024, 512, null, null),
        ],
        MediaKind.Audio =>
        [
            new("audio", "audio/mpeg", 5 * 1024 * 1024, null, 1, 300_000),
        ],
        MediaKind.Video =>
        [
            new("video", "video/mp4", 25 * 1024 * 1024, 1280, 1, 60_000),
            new("poster", "image/webp", 512 * 1024, 512, null, null),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}

public sealed class MediaVariant
{
    private MediaVariant()
    {
    }

    public Guid Id { get; private set; }
    public Guid MediaId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public byte[] Bytes { get; private set; } = [];
    public int ByteSize { get; private set; }
    public string Sha256 { get; private set; } = string.Empty;
    public int? Width { get; private set; }
    public int? Height { get; private set; }
    public int? DurationMs { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static MediaVariant Create(
        Guid id, Guid mediaId, string name, string contentType, byte[] bytes, int? width, int? height,
        int? durationMs, DateTimeOffset now)
    {
        if (id == Guid.Empty || mediaId == Guid.Empty) throw new MediaValidationException("Variant IDs are required.");
        if (bytes.Length == 0) throw new MediaValidationException("A processed variant cannot be empty.");
        return new MediaVariant
        {
            Id = id,
            MediaId = mediaId,
            Name = name,
            ContentType = contentType,
            Bytes = bytes,
            ByteSize = bytes.Length,
            Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
            Width = width,
            Height = height,
            DurationMs = durationMs,
            CreatedAt = now,
        };
    }

    internal void AssignTo(Guid mediaId) => MediaId = mediaId;
}

public sealed class MediaAsset
{
    public const int MaxAttempts = 3;
    public const int MaxFailureLength = 1000;

    private MediaAsset()
    {
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public MediaKind Kind { get; private set; }
    public MediaStatus Status { get; private set; }
    public string DeclaredContentType { get; private set; } = string.Empty;
    public int OriginalSizeBytes { get; private set; }
    public byte[] OriginalBytes { get; private set; } = [];
    public int AttemptCount { get; private set; }
    public long FencingToken { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }
    public string? FailureReason { get; private set; }
    public int? Width { get; private set; }
    public int? Height { get; private set; }
    public int? DurationMs { get; private set; }
    public Guid? AttachedPostId { get; private set; }
    public DateTimeOffset? PurgedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }
    public List<MediaVariant> Variants { get; private set; } = [];

    public static MediaAsset Create(
        Guid id, Guid ownerId, MediaKind kind, string declaredContentType, byte[] originalBytes, DateTimeOffset now)
    {
        if (id == Guid.Empty) throw new MediaValidationException("Media ID is required.");
        if (ownerId == Guid.Empty) throw new MediaValidationException("Owner ID is required.");
        if (!MediaPolicy.TryResolveKind(declaredContentType, out var resolved) || resolved != kind)
            throw new MediaValidationException("The declared content type does not match the media kind.");
        if (originalBytes.Length == 0) throw new MediaValidationException("Uploaded media is empty.");
        if (originalBytes.Length > MediaPolicy.MaxInputBytes(kind))
            throw new MediaValidationException($"The upload exceeds the {MediaPolicy.MaxInputBytes(kind)}-byte limit.");
        var utc = now.ToUniversalTime();
        return new MediaAsset
        {
            Id = id,
            OwnerId = ownerId,
            Kind = kind,
            Status = MediaStatus.Queued,
            DeclaredContentType = declaredContentType.Trim().ToLowerInvariant(),
            OriginalSizeBytes = originalBytes.Length,
            OriginalBytes = originalBytes,
            CreatedAt = utc,
            UpdatedAt = utc,
        };
    }

    public bool IsClaimable(DateTimeOffset now) =>
        AttemptCount < MaxAttempts &&
        (Status == MediaStatus.Queued ||
         (Status == MediaStatus.Processing && LeaseExpiresAt is { } lease && lease <= now));

    public void Claim(long fencingToken, DateTimeOffset now, TimeSpan lease)
    {
        if (!IsClaimable(now)) throw new InvalidOperationException("The media job cannot be claimed.");
        Status = MediaStatus.Processing;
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

    public void Complete(
        long fencingToken, IReadOnlyCollection<MediaVariant> variants, DateTimeOffset now)
    {
        RequireLease(fencingToken);
        if (Status != MediaStatus.Processing) throw new MediaConflictException("The media job is not processing.");
        if (AttachedPostId is not null || PurgedAt is not null)
            throw new MediaConflictException("The media can no longer be completed.");
        var rules = MediaVariantRule.For(Kind);
        if (variants.Count != rules.Count)
            throw new InvalidMediaWorkerResultException("The worker reported an incomplete variant set.");
        var byName = new Dictionary<string, MediaVariant>(StringComparer.Ordinal);
        foreach (var variant in variants)
        {
            if (!byName.TryAdd(variant.Name, variant))
                throw new InvalidMediaWorkerResultException("The worker reported duplicate variant names.");
        }

        foreach (var rule in rules)
        {
            if (!byName.TryGetValue(rule.Name, out var variant))
                throw new InvalidMediaWorkerResultException($"The worker omitted the '{rule.Name}' variant.");
            if (!string.Equals(variant.ContentType, rule.ContentType, StringComparison.OrdinalIgnoreCase))
                throw new InvalidMediaWorkerResultException(
                    $"Variant '{rule.Name}' has an unsupported content type.");
            if (variant.ByteSize <= 0 || variant.ByteSize > rule.MaxBytes)
                throw new InvalidMediaWorkerResultException(
                    $"Variant '{rule.Name}' is outside its size limit.");
            if (rule.MaxDimension is { } maxDimension)
            {
                if (variant.Width is not { } width || variant.Height is not { } height ||
                    width < 1 || height < 1 || !FitsDimensions(Kind, width, height, maxDimension))
                    throw new InvalidMediaWorkerResultException(
                        $"Variant '{rule.Name}' has unsupported dimensions.");
            }

            if (rule.MinDurationMs is { } minDuration)
            {
                if (variant.DurationMs is not { } duration || duration < minDuration ||
                    duration > rule.MaxDurationMs!.Value)
                    throw new InvalidMediaWorkerResultException(
                        $"Variant '{rule.Name}' has an unsupported duration.");
            }
        }

        if (Kind == MediaKind.Video)
        {
            var video = byName["video"];
            if (video.Width is not { } width || video.Height is not { } height ||
                Math.Max(width, height) > 1280 || Math.Min(width, height) > 720)
                throw new InvalidMediaWorkerResultException("The video output exceeds 1280x720.");
        }

        foreach (var variant in variants) variant.AssignTo(Id);
        Variants.Clear();
        Variants.AddRange(variants);
        Width = byName.TryGetValue("full", out var full) ? full.Width
            : byName.TryGetValue("video", out var videoVariant) ? videoVariant.Width : null;
        Height = byName.TryGetValue("full", out var fullHeight) ? fullHeight.Height
            : byName.TryGetValue("video", out var videoHeight) ? videoHeight.Height : null;
        DurationMs = byName.TryGetValue("audio", out var audioVariant) ? audioVariant.DurationMs
            : byName.TryGetValue("video", out var videoDuration) ? videoDuration.DurationMs : null;
        Status = MediaStatus.Ready;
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
            Status = MediaStatus.Failed;
            OriginalBytes = [];
        }
        else
        {
            Status = MediaStatus.Queued;
        }

        UpdatedAt = now.ToUniversalTime();
    }

    public void Attach(Guid postId, DateTimeOffset now)
    {
        if (postId == Guid.Empty) throw new MediaValidationException("Post ID is required.");
        if (Status != MediaStatus.Ready) throw new MediaConflictException("Media is not ready to be attached.");
        if (AttachedPostId is not null || PurgedAt is not null)
            throw new MediaConflictException("Media is already attached or deleted.");
        AttachedPostId = postId;
        UpdatedAt = now.ToUniversalTime();
    }

    public void Purge(DateTimeOffset now)
    {
        PurgedAt ??= now.ToUniversalTime();
        UpdatedAt = now.ToUniversalTime();
    }

    private void RequireLease(long fencingToken)
    {
        if (FencingToken != fencingToken || LeaseExpiresAt is null) throw new StaleMediaLeaseException();
    }

    private static bool FitsDimensions(MediaKind kind, int width, int height, int maxDimension)
    {
        if (width < 1 || height < 1) return false;
        if (kind == MediaKind.Video && maxDimension == 1280)
            return Math.Max(width, height) <= 1280 && Math.Min(width, height) <= 720;
        return Math.Max(width, height) <= maxDimension;
    }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];
}
