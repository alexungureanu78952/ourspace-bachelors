using System.Text.Json;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record PublicProfileResponse(
    Guid ProfileId, string Handle, string DisplayName, Guid ArtifactId, string? AvatarAssetId);

public sealed record PublicArtifactResponse(string Html, IReadOnlyDictionary<string, string> Headers);

/// <summary>
/// Anonymous reading of published profiles. Only the publication pointer is visible; unpublished profiles and
/// drafts are indistinguishable from missing profiles (ADR-018).
/// </summary>
public sealed class PublicProfileOperations(
    IProfileStore profiles, IBuildStore builds, IPublicationStore publications, IModerationStore moderation,
    IArtifactRevocationStore revocations, IAccountStatusLookup accountStatuses)
{
    public async Task<PublicProfileResponse?> GetAsync(string handle, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(handle) || handle.Length > 30) return null;
        var profile = await profiles.FindByHandleAsync(handle, cancellationToken);
        if (profile is null) return null;
        if (!await accountStatuses.IsPubliclyVisibleAsync(profile.OwnerId, cancellationToken)) return null;
        var publication = await publications.FindAsync(profile.Id, cancellationToken);
        if (publication?.ArtifactId is not { } artifactId) return null;
        var review = await moderation.FindByArtifactAsync(profile.Id, artifactId, cancellationToken);
        if (review?.IsApproved != true) return null;
        if (await revocations.FindAsync(artifactId, cancellationToken) is not null) return null;
        return new PublicProfileResponse(
            profile.Id, profile.Handle, profile.DisplayName, artifactId, profile.GetContent().Avatar?.AssetId);
    }

    public async Task<PublicArtifactResponse?> OpenArtifactAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var profile = await profiles.FindAsync(profileId, cancellationToken);
        if (profile is null) return null;
        if (!await accountStatuses.IsPubliclyVisibleAsync(profile.OwnerId, cancellationToken)) return null;
        var publication = await publications.FindAsync(profile.Id, cancellationToken);
        if (publication?.ArtifactId is not { } artifactId) return null;
        var review = await moderation.FindByArtifactAsync(profile.Id, artifactId, cancellationToken);
        if (review?.IsApproved != true) return null;
        if (await revocations.FindAsync(artifactId, cancellationToken) is not null) return null;
        var artifact = await builds.FindArtifactAsync(artifactId, cancellationToken);
        if (artifact is null || artifact.ProfileId != profile.Id || artifact.IsPurged) return null;
        var headers = JsonSerializer.Deserialize<Dictionary<string, string>>(artifact.Headers) ?? [];
        return new PublicArtifactResponse(artifact.Html, headers);
    }
}
