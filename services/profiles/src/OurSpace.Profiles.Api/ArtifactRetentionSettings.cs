using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

/// <summary>
/// Bounds how much build history the service keeps. Published versions stay restorable by count and age; older
/// HTML bytes are purged while their history rows remain. Never-published builds are deleted after a short window.
/// </summary>
public sealed class ArtifactRetentionSettings
{
    public int PublishedVersionsToKeep { get; set; } = 30;

    public int PublishedDays { get; set; } = 365;

    public int UnpublishedDays { get; set; } = 14;

    public int AuditDays { get; set; } = 730;

    public int IntervalMinutes { get; set; } = 60;

    public int BatchSize { get; set; } = 500;

    public ArtifactRetentionPolicy ToPolicy() => new(
        PublishedVersionsToKeep, PublishedDays, UnpublishedDays, AuditDays, BatchSize);
}
