namespace OurSpace.Profiles.Application;

public sealed record PublicationResponse(
    Guid ProfileId, Guid? ArtifactId, int Version, DateTimeOffset? UpdatedAt, Guid? UpdatedBy,
    string? ModerationStatus, string? ModerationReason, Guid? ModerationReviewId);

public sealed record PublicationAuditResponse(
    Guid Id, Guid ProfileId, Guid ActorId, string Action, Guid? PreviousArtifactId, Guid? NewArtifactId,
    int PublicationVersion, DateTimeOffset CreatedAt, string CorrelationId,
    DateTimeOffset? NewArtifactCreatedAt = null, Guid? NewArtifactRevisionId = null, bool NewArtifactPurged = false);

public sealed class PublicationVersionMismatchException()
    : Exception("The publication version does not match If-Match.");

public sealed class PublicationRejectedException(string message) : Exception(message);

public sealed class PublicationModerationRejectedException(string reason) : Exception(
    "The page was rejected by moderation and cannot be published.")
{
    public string Reason { get; } = reason;
}

/// <summary>A publish attempt that failed validation, required consent or warning acknowledgement.</summary>
public sealed class PublicationValidationRejectedException(string code, PublicationValidationResponse report)
    : Exception("The publication did not pass pre-publication validation.")
{
    public string Code { get; } = code;
    public PublicationValidationResponse Report { get; } = report;
}
