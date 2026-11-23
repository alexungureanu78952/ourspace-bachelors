using System.Diagnostics;
using System.Text.Json;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record PublicationResponse(
    Guid ProfileId, Guid? ArtifactId, int Version, DateTimeOffset? UpdatedAt, Guid? UpdatedBy);

public sealed record PublicationAuditResponse(
    Guid Id, Guid ProfileId, Guid ActorId, string Action, Guid? PreviousArtifactId, Guid? NewArtifactId,
    int PublicationVersion, DateTimeOffset CreatedAt, string CorrelationId);

public sealed class PublicationVersionMismatchException()
    : Exception("The publication version does not match If-Match.");

public sealed class PublicationRejectedException(string message) : Exception(message);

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
    ICurrentUser currentUser, TimeProvider clock)
{
    private readonly ProfileAccess access = new(currentUser, profiles);

    public async Task<PublicationResponse?> GetAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var publication = await publications.FindAsync(profile.Id, cancellationToken);
        return publication is null ? null : ToResponse(publication);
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
        return revision is null ? null : PublicationValidator.Validate(profile, revision, artifact);
    }

    public async Task<IReadOnlyList<PublicationAuditResponse>?> HistoryAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var (_, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;
        var history = await publications.HistoryAsync(profile.Id, cancellationToken);
        return history.Select(a => new PublicationAuditResponse(
            a.Id, a.ProfileId, a.ActorId, a.Action, a.PreviousArtifactId, a.NewArtifactId,
            a.PublicationVersion, a.CreatedAt, a.CorrelationId)).ToList();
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
            Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"), stored?.Id);
        try
        {
            await publications.SaveAsync(publication, audit, stored, cancellationToken);
        }
        catch (ConcurrentUpdateException)
        {
            throw new PublicationVersionMismatchException();
        }

        return ToResponse(publication);
    }

    private static PublicationResponse ToResponse(ProfilePublication publication) => new(
        publication.ProfileId, publication.ArtifactId, publication.Version,
        publication.UpdatedAt, publication.UpdatedBy);
}
