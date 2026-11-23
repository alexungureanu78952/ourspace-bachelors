using OurSpace.Profiles.Domain;
using Xunit;

namespace OurSpace.Profiles.UnitTests;

public sealed class AvatarTests
{
    private static byte[] WebP() =>
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P'];

    [Fact]
    public void UploadsAreBoundedAndLeasesClearTheOriginalBytes()
    {
        Assert.Throws<ProfileValidationException>(() =>
            AvatarJob.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [], DateTimeOffset.UtcNow));
        var job = AvatarJob.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [1, 2, 3], DateTimeOffset.UtcNow);
        job.Claim(7, DateTimeOffset.UtcNow, TimeSpan.FromSeconds(30));
        job.Complete(7, Guid.NewGuid(), DateTimeOffset.UtcNow);
        Assert.Equal(AvatarJobStatus.Completed, job.Status);
        Assert.Empty(job.OriginalBytes);
        Assert.NotNull(job.AssetId);
    }

    [Fact]
    public void ExhaustedLeasesFailTheJob()
    {
        var now = DateTimeOffset.UtcNow;
        var job = AvatarJob.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [1], now);
        for (var attempt = 1; attempt <= AvatarJob.MaxAttempts; attempt++)
        {
            job.Claim(attempt, now, TimeSpan.FromSeconds(30));
            job.Fail(attempt, "provider failure", now);
        }

        Assert.Equal(AvatarJobStatus.Failed, job.Status);
        Assert.Empty(job.OriginalBytes);
    }

    [Fact]
    public void AvatarReviewsRequireAHumanDecisionEvenAfterAiApproval()
    {
        var now = DateTimeOffset.UtcNow;
        var review = ModerationReview.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now);
        review.Claim(1, now, TimeSpan.FromMinutes(1));
        review.ReportAi(1, true, "test", "test", "", "Looks fine.", true, now);
        Assert.Equal(ModerationStatus.PendingHuman, review.Status);
        Assert.Contains("human review", review.AiReason, StringComparison.OrdinalIgnoreCase);

        review.Decide(Guid.NewGuid(), true, "Image reviewed.", now);
        Assert.Equal(ModerationStatus.Approved, review.Status);
    }

    [Fact]
    public void ProcessedAssetsMustBeBoundedWebPImages()
    {
        var job = AvatarJob.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [1], DateTimeOffset.UtcNow);
        Assert.Throws<ProfileValidationException>(() =>
            ProfileAsset.Create(Guid.NewGuid(), job, [1, 2, 3], new string('a', 64), 512, 512, DateTimeOffset.UtcNow));
        var asset = ProfileAsset.Create(
            Guid.NewGuid(), job, WebP(), new string('a', 64), 512, 512, DateTimeOffset.UtcNow);
        Assert.Equal("image/webp", asset.ContentType);
        Assert.Equal(512, asset.Width);
    }
}
