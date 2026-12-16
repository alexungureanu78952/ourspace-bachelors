using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record ArtifactRevocationResponse(
    Guid Id, Guid ArtifactId, Guid ProfileId, Guid RevokedBy, string Reason, DateTimeOffset CreatedAt);

/// <summary>
/// Operator controls for artifacts. Revocation is append-only: it disables public delivery and future publication
/// without mutating the artifact or pretending the build never happened.
/// </summary>
public sealed class ArtifactOperations(
    IProfileStore profiles, IBuildStore builds, IModerationStore moderation, IArtifactRevocationStore revocations,
    ICurrentUser currentUser, IAccountEligibilityService eligibility, TimeProvider clock)
{
    private readonly ProfileAccess access = new(currentUser, profiles, eligibility);

    public async Task<ArtifactRevocationResponse?> RevokeAsync(
        Guid artifactId, string reason, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        if (!currentUser.IsInRole(ModerationOperations.AdministratorRole))
            throw new ModerationForbiddenException();
        if (string.IsNullOrWhiteSpace(reason))
            throw new ModerationStateException("A revocation reason is required.");

        var artifact = await builds.FindArtifactAsync(artifactId, cancellationToken);
        if (artifact is null) return null;
        if (await revocations.FindAsync(artifactId, cancellationToken) is { } existing)
            return ToResponse(existing);

        var now = clock.GetUtcNow();
        var revocation = ArtifactRevocation.Create(
            Guid.NewGuid(), artifact.Id, artifact.ProfileId, userId, reason, now);
        var review = await moderation.FindByArtifactAsync(artifact.ProfileId, artifact.Id, cancellationToken);
        review?.Revoke(reason, now);
        await revocations.SaveAsync(revocation, review, cancellationToken);
        return ToResponse(revocation);
    }

    private static ArtifactRevocationResponse ToResponse(ArtifactRevocation revocation) => new(
        revocation.Id, revocation.ArtifactId, revocation.ProfileId, revocation.RevokedBy,
        revocation.Reason, revocation.CreatedAt);
}
