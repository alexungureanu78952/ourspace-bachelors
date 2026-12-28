using OurSpace.Content.Domain;
using Xunit;

namespace OurSpace.Content.UnitTests;

public sealed class MediaDomainTests
{
    [Fact]
    public void MediaAssetCompletesWithValidVariantsAndCanBeAttachedAndPurged()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var owner = Guid.NewGuid();
        var asset = MediaAsset.Create(Guid.NewGuid(), owner, MediaKind.Image, "image/jpeg", [1, 2, 3], now);
        Assert.Equal(MediaStatus.Queued, asset.Status);
        Assert.True(asset.IsClaimable(now));
        asset.Claim(42, now, TimeSpan.FromMinutes(5));
        Assert.Equal(MediaStatus.Processing, asset.Status);
        Assert.Equal(1, asset.AttemptCount);
        Assert.False(asset.IsClaimable(now));
        asset.Heartbeat(42, now.AddMinutes(1), TimeSpan.FromMinutes(5));
        asset.Complete(42,
        [
            MediaVariant.Create(Guid.NewGuid(), asset.Id, "full", "image/webp", [1, 2], 100, 80, null, now),
            MediaVariant.Create(Guid.NewGuid(), asset.Id, "thumb", "image/webp", [3], 25, 20, null, now),
        ], now.AddMinutes(2));
        Assert.Equal(MediaStatus.Ready, asset.Status);
        Assert.Equal(2, asset.Variants.Count);
        Assert.Equal(100, asset.Width);
        Assert.Equal(80, asset.Height);
        Assert.Empty(asset.OriginalBytes);

        var postId = Guid.NewGuid();
        asset.Attach(postId, now.AddMinutes(3));
        Assert.Equal(postId, asset.AttachedPostId);
        Assert.Throws<MediaConflictException>(() => asset.Attach(Guid.NewGuid(), now.AddMinutes(4)));
        asset.Purge(now.AddMinutes(5));
        Assert.Equal(now.AddMinutes(5), asset.PurgedAt);
        asset.Purge(now.AddMinutes(6));
        Assert.Equal(now.AddMinutes(5), asset.PurgedAt);
    }

    [Fact]
    public void MediaAssetRejectsInvalidCreationAndInvalidWorkerVariants()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Throws<MediaValidationException>(() =>
            MediaAsset.Create(Guid.Empty, Guid.NewGuid(), MediaKind.Image, "image/png", [1], now));
        Assert.Throws<MediaValidationException>(() =>
            MediaAsset.Create(Guid.NewGuid(), Guid.Empty, MediaKind.Image, "image/png", [1], now));
        Assert.Throws<MediaValidationException>(() =>
            MediaAsset.Create(Guid.NewGuid(), Guid.NewGuid(), MediaKind.Image, "audio/mpeg", [1], now));
        Assert.Throws<MediaValidationException>(() =>
            MediaAsset.Create(Guid.NewGuid(), Guid.NewGuid(), MediaKind.Image, "image/png", [], now));
        Assert.Throws<MediaValidationException>(() =>
            MediaAsset.Create(Guid.NewGuid(), Guid.NewGuid(), MediaKind.Video, "video/mp4",
                new byte[50 * 1024 * 1024 + 1], now));

        var asset = MediaAsset.Create(Guid.NewGuid(), Guid.NewGuid(), MediaKind.Image, "image/png", [1], now);
        asset.Claim(1, now, TimeSpan.FromMinutes(5));
        Assert.Throws<InvalidMediaWorkerResultException>(() => asset.Complete(1,
            [MediaVariant.Create(Guid.NewGuid(), asset.Id, "full", "image/webp", [1], 100, 100, null, now)], now));
        Assert.Equal(MediaStatus.Processing, asset.Status);
        Assert.Throws<InvalidMediaWorkerResultException>(() => asset.Complete(1,
        [
            MediaVariant.Create(Guid.NewGuid(), asset.Id, "full", "image/webp", [1], 4096, 4096, null, now),
            MediaVariant.Create(Guid.NewGuid(), asset.Id, "thumb", "image/webp", [1], 25, 25, null, now),
        ], now));
        Assert.Throws<InvalidMediaWorkerResultException>(() => asset.Complete(1,
        [
            MediaVariant.Create(Guid.NewGuid(), asset.Id, "full", "image/png", [1], 100, 100, null, now),
            MediaVariant.Create(Guid.NewGuid(), asset.Id, "thumb", "image/webp", [1], 25, 25, null, now),
        ], now));
        Assert.Throws<StaleMediaLeaseException>(() => asset.Heartbeat(99, now, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void MediaAssetFailuresRetryUpToTheAttemptLimit()
    {
        var now = DateTimeOffset.UtcNow;
        var asset = MediaAsset.Create(Guid.NewGuid(), Guid.NewGuid(), MediaKind.Audio, "audio/mpeg", [1], now);
        for (var attempt = 1; attempt <= MediaAsset.MaxAttempts; attempt++)
        {
            asset.Claim(attempt, now, TimeSpan.FromMinutes(5));
            asset.Fail(attempt, "bad input", now);
            Assert.Equal(attempt < MediaAsset.MaxAttempts ? MediaStatus.Queued : MediaStatus.Failed, asset.Status);
            Assert.Equal("bad input", asset.FailureReason);
        }

        Assert.False(asset.IsClaimable(now));
        Assert.Empty(asset.OriginalBytes);
        Assert.Throws<InvalidOperationException>(() => asset.Claim(4, now, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void VideoCompletionEnforcesDurationAndDimensionLimits()
    {
        var now = DateTimeOffset.UtcNow;
        var asset = MediaAsset.Create(Guid.NewGuid(), Guid.NewGuid(), MediaKind.Video, "video/mp4", [1], now);
        asset.Claim(10, now, TimeSpan.FromMinutes(5));
        Assert.Throws<InvalidMediaWorkerResultException>(() => asset.Complete(10,
        [
            MediaVariant.Create(Guid.NewGuid(), asset.Id, "video", "video/mp4", [1], 1920, 1080, 1000, now),
            MediaVariant.Create(Guid.NewGuid(), asset.Id, "poster", "image/webp", [1], 512, 288, null, now),
        ], now));
        asset.Complete(10,
        [
            MediaVariant.Create(Guid.NewGuid(), asset.Id, "video", "video/mp4", [1], 1280, 720, 1000, now),
            MediaVariant.Create(Guid.NewGuid(), asset.Id, "poster", "image/webp", [1], 512, 288, null, now),
        ], now);
        Assert.Equal(MediaStatus.Ready, asset.Status);
        Assert.Equal(1000, asset.DurationMs);
    }
}
