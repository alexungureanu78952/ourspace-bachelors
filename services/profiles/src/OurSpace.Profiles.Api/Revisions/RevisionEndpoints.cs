using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Api;

internal static class RevisionEndpoints
{
    public static void MapRevisionEndpoints(this RouteGroupBuilder profiles)
    {
        profiles.MapPost("/{profileId:guid}/revisions", async (Guid profileId, HttpContext context, RevisionOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<CreateRevisionRequest>(context, BoundedJson.RevisionRequestBytes);
            if (error is not null) return error;
            var manifest = request!.Source?.Manifest;
            var files = request.Source?.Files;
            var missing = new Dictionary<string, string[]>();
            if (manifest?.SchemaVersion is null) missing["source.manifest.schemaVersion"] = ["Required."];
            if (manifest?.RuntimeVersion is null) missing["source.manifest.runtimeVersion"] = ["Required."];
            if (manifest?.PolicyVersion is null) missing["source.manifest.policyVersion"] = ["Required."];
            if (manifest?.EntryPoint is null) missing["source.manifest.entryPoint"] = ["Required."];
            var documentAuthoring = manifest?.SchemaVersion == SourceBundleV2.SchemaVersionV2 &&
                manifest.Authoring == SourceBundleV2.AuthoringDocument;
            if (manifest?.SchemaVersion == SourceBundleV2.SchemaVersionV2 && manifest.Authoring is null)
            {
                missing["source.manifest.authoring"] = ["Required for profile-source-v2."];
            }

            if (documentAuthoring)
            {
                if (files?.ProfileJson is null) missing["source.files.profile.json"] = ["Required."];
                if (files?.ProfileTsx is not null) missing["source.files.Profile.tsx"] = ["Not allowed in a document bundle."];
                if (files?.StylesCss is not null) missing["source.files.styles.css"] = ["Not allowed in a document bundle."];
            }
            else
            {
                if (files?.ProfileTsx is null) missing["source.files.Profile.tsx"] = ["Required."];
                if (files?.StylesCss is null) missing["source.files.styles.css"] = ["Required."];
                if (files?.ProfileJson is not null) missing["source.files.profile.json"] = ["Not allowed in a code bundle."];
            }

            if (missing.Count > 0) return Results.ValidationProblem(missing);

            RevisionResponse? revision;
            if (manifest!.SchemaVersion == SourceBundleV2.SchemaVersionV2)
            {
                var source = SourceBundleV2.Create(manifest.SchemaVersion!, manifest.RuntimeVersion!, manifest.PolicyVersion!, manifest.EntryPoint!,
                    manifest.Authoring!, files!.ProfileJson ?? string.Empty, files.ProfileTsx ?? string.Empty, files.StylesCss ?? string.Empty);
                revision = await operations.CreateV2Async(profileId, request.ParentRevisionId, source, cancellationToken);
            }
            else
            {
                revision = await operations.CreateManualAsync(profileId, request.ParentRevisionId,
                    new SourceManifestDto(manifest.SchemaVersion!, manifest.RuntimeVersion!, manifest.PolicyVersion!, manifest.EntryPoint!, SourceBundleV2.AuthoringCode),
                    files!.ProfileTsx!, files.StylesCss!, cancellationToken);
            }

            return revision is null
                ? Results.NotFound()
                : Results.Created($"/api/v1/profiles/{profileId}/revisions/{revision.Id}", revision);
        });
        profiles.MapGet("/{profileId:guid}/revisions", async (Guid profileId, string? cursor, int? limit, RevisionOperations operations, CancellationToken cancellationToken) =>
        {
            var page = await operations.ListAsync(profileId, cursor, limit, cancellationToken);
            return page is null ? Results.NotFound() : Results.Ok(page);
        });
        profiles.MapGet("/{profileId:guid}/revisions/{revisionId:guid}", async (Guid profileId, Guid revisionId, RevisionOperations operations, CancellationToken cancellationToken) =>
        {
            var revision = await operations.GetAsync(profileId, revisionId, cancellationToken);
            return revision is null ? Results.NotFound() : Results.Ok(revision);
        });
    }
}
