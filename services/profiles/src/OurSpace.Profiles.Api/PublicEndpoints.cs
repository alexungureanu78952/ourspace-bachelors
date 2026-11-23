using Microsoft.Extensions.Options;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

internal static class PublicEndpoints
{
    public static void MapPublicProfileApi(this WebApplication app) =>
        app.MapGet("/api/v1/public/profiles/{handle}", async (
            string handle, PublicProfileOperations operations, IOptions<PreviewSettings> settings,
            CancellationToken cancellationToken) =>
            await operations.GetAsync(handle, cancellationToken) is { } profile
                ? Results.Ok(new
                {
                    profile.ProfileId,
                    profile.Handle,
                    profile.DisplayName,
                    profile.AvatarAssetId,
                    pageUrl = settings.Value.ContentOrigin + "/public/profiles/" + profile.ProfileId,
                })
                : Results.NotFound()).AllowAnonymous();

    public static void MapPublicArtifact(this WebApplication app) =>
        app.MapGet("/public/profiles/{profileId:guid}", async (
            Guid profileId, HttpContext context, PublicProfileOperations operations, CancellationToken cancellationToken) =>
        {
            var artifact = await operations.OpenArtifactAsync(profileId, cancellationToken);
            if (artifact is null) return Results.NotFound();
            foreach (var (name, value) in artifact.Headers)
            {
                if (name != "Content-Type") context.Response.Headers[name] = value;
            }

            // Published pages are public but the pointer may change; revalidate rather than cache a stale revision.
            context.Response.Headers.CacheControl = "no-cache";
            return Results.Content(
                artifact.Html,
                artifact.Headers.TryGetValue("Content-Type", out var contentType)
                    ? contentType
                    : "text/html; charset=utf-8");
        }).AllowAnonymous();
}
