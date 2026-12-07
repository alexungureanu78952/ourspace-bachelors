using System.Diagnostics;
using System.Text.Json;
using OurSpace.Profiles.Domain;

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

/// <summary>
/// Owner-facing publication pointer. Publication never rebuilds or mutates artifacts; it selects an existing
/// eligible artifact, advances the version and writes an audit record in the same transaction (ADR-003, ADR-013).
/// </summary>
public sealed class PublicationOperations(
    IProfileStore profiles, IRevisionStore revisions, IBuildStore builds, IPublicationStore publications,
    IModerationStore moderation, IArtifactRevocationStore revocations, ICurrentUser currentUser, TimeProvider clock)
{
    private readonly ProfileAccess access = new(currentUser, profiles);

    public async Task<PublicationResponse?> GetAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var publication = await publications.FindAsync(profile.Id, cancellationToken);
        if (publication is null) return null;
        var review = publication.ArtifactId is { } artifactId
            ? await moderation.FindByArtifactAsync(profile.Id, artifactId, cancellationToken)
            : null;
        return ToResponse(publication, review);
    }

    /// <summary>Returns the pre-publication checklist without changing the publication pointer.</summary>
    public async Task<PublicationValidationResponse?> ValidateAsync(
        Guid profileId, Guid? artifactId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var artifact = artifactId is { } id
            ? await builds.FindArtifactAsync(id, cancellationToken)
            : await builds.FindLatestArtifactAsync(profile.Id, cancellationToken);
        if (artifact is null || artifact.ProfileId != profile.Id) return null;
        var revision = await revisions.FindAsync(profile.Id, artifact.RevisionId, cancellationToken);
        if (revision is null) return null;
        if (artifact.IsPurged)
        {
            return new PublicationValidationResponse(
                artifact.Id, revision.Id, artifact.CreatedAt, artifact.ContentVersion, profile.ContentVersion,
                [
                    new PublicationFinding("ARTIFACT_PURGED", "error",
                        "This version was retired by the retention policy and can no longer be restored.",
                        "", null),
                ],
                []);
        }

        var report = PublicationValidator.Validate(profile, revision, artifact);
        return await revocations.FindAsync(artifact.Id, cancellationToken) is null
            ? report
            : report with
            {
                Errors =
                [
                    .. report.Errors,
                    new PublicationFinding("ARTIFACT_REVOKED", "error",
                        "This artifact was revoked by an operator and cannot be published.", "", null),
                ],
            };
    }

    public async Task<IReadOnlyList<PublicationAuditResponse>?> HistoryAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var history = await publications.HistoryAsync(profile.Id, cancellationToken);
        var artifacts = new Dictionary<Guid, ProfileArtifact>();
        foreach (var artifactId in history
                     .Where(item => item.NewArtifactId is not null)
                     .Select(item => item.NewArtifactId!.Value)
                     .Distinct())
        {
            if (await builds.FindArtifactAsync(artifactId, cancellationToken) is { } artifact)
            {
                artifacts[artifactId] = artifact;
            }
        }

        return history.Select(a =>
        {
            var artifact = a.NewArtifactId is { } id && artifacts.TryGetValue(id, out var found)
                ? found
                : null;
            return new PublicationAuditResponse(
                a.Id, a.ProfileId, a.ActorId, a.Action, a.PreviousArtifactId, a.NewArtifactId,
                a.PublicationVersion, a.CreatedAt, a.CorrelationId,
                artifact?.CreatedAt, artifact?.RevisionId, artifact?.IsPurged ?? false);
        }).ToList();
    }

    /// <summary>
    /// Publishes an artifact after deterministic validation and consent, or unpublishes with a null artifact.
    /// Errors block, warnings need acceptance and moderation consent is always required for publishing.
    /// </summary>
    public async Task<PublicationResponse?> SetAsync(
        Guid profileId, Guid? artifactId, int expectedVersion, bool acceptWarnings, bool acceptModeration,
        CancellationToken cancellationToken)
    {
        var (userId, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var publication = await publications.FindAsync(profile.Id, cancellationToken);
        if (publication is null) return null;
        if (publication.Version != expectedVersion) throw new PublicationVersionMismatchException();

        ProfileArtifact? artifact = null;
        PublicationValidationResponse? validation = null;
        if (artifactId is { } id)
        {
            artifact = await builds.FindArtifactAsync(id, cancellationToken);
            if (artifact is null || artifact.ProfileId != profile.Id)
            {
                throw new PublicationRejectedException("artifactId must reference a build of this profile.");
            }

            if (artifact.IsPurged)
            {
                throw new PublicationRejectedException(
                    "This version was retired by the retention policy and can no longer be published.");
            }

            if (await revocations.FindAsync(artifact.Id, cancellationToken) is not null)
            {
                throw new PublicationRejectedException(
                    "This artifact was revoked by an operator and cannot be published.");
            }

            var revision = await revisions.FindAsync(profile.Id, artifact.RevisionId, cancellationToken)
                ?? throw new PublicationRejectedException("The artifact revision is missing.");
            validation = PublicationValidator.Validate(profile, revision, artifact);
            if (!validation.IsValid)
                throw new PublicationValidationRejectedException("PUBLICATION_VALIDATION_FAILED", validation);
            if (!acceptModeration)
                throw new PublicationValidationRejectedException("PUBLICATION_MODERATION_CONSENT_REQUIRED", validation);
            if (validation.RequiresWarningAcknowledgement && !acceptWarnings)
                throw new PublicationValidationRejectedException("PUBLICATION_WARNINGS_NOT_ACCEPTED", validation);
        }

        ModerationReview? newReview = null;
        ModerationReview? review = null;
        if (artifact is not null)
        {
            review = await moderation.FindByArtifactAsync(profile.Id, artifact.Id, cancellationToken);
            if (review is null)
            {
                newReview = ModerationReview.Create(Guid.NewGuid(), profile.Id, artifact.Id, clock.GetUtcNow());
                review = newReview;
            }
            else if (review.Status == ModerationStatus.Rejected)
            {
                throw new PublicationModerationRejectedException(
                    review.AiReason ?? "A moderator rejected this page.");
            }
        }

        var now = clock.GetUtcNow();
        var previousArtifactId = publication.ArtifactId;
        var action = artifactId is null ? "unpublish" : "publish";
        if (artifact is not null && previousArtifactId is { } previousId && previousId != artifact.Id)
        {
            var previous = await builds.FindArtifactAsync(previousId, cancellationToken);
            if (previous is not null && artifact.CreatedAt < previous.CreatedAt) action = "rollback";
        }

        PublicationValidation? stored = null;
        if (validation is not null && artifact is not null)
        {
            stored = PublicationValidation.Create(
                Guid.NewGuid(), profile.Id, artifact.Id, "accepted",
                JsonSerializer.Serialize(validation, BuildOperations.Json), userId, now);
        }

        publication.SetArtifact(artifactId, userId, now);
        var audit = PublicationAudit.Create(
            profile.Id, userId, action, previousArtifactId, artifactId, publication.Version, now,
            Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"), stored?.Id, review?.Id);
        try
        {
            await publications.SaveAsync(publication, audit, stored, newReview, cancellationToken);
        }
        catch (ConcurrentUpdateException)
        {
            throw new PublicationVersionMismatchException();
        }

        return ToResponse(publication, review);
    }

    private static PublicationResponse ToResponse(ProfilePublication publication, ModerationReview? review) => new(
        publication.ProfileId, publication.ArtifactId, publication.Version,
        publication.UpdatedAt, publication.UpdatedBy,
        review is null
            ? null
            : review.Status switch
            {
                ModerationStatus.PendingAi => "pending_ai",
                ModerationStatus.PendingHuman => "pending_human",
                ModerationStatus.Approved => "approved",
                ModerationStatus.Rejected => "rejected",
                _ => null,
            },
        review?.AiReason, review?.Id);
}
