using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class ArtifactEndpoints
{
    public static void MapArtifactEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/artifacts/{artifactId:guid}/revocation", async (Guid artifactId, HttpContext context, ProfilesBackend profiles) =>
        {
            const int maxBytes = 8 * 1024;
            if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
            if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            using var buffer = new MemoryStream();
            var chunk = new byte[1024];
            int read;
            while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
            {
                if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                buffer.Write(chunk, 0, read);
            }

            return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Post,
                $"/api/v1/artifacts/{artifactId}/revocation", buffer.ToArray()), context.RequestAborted);
        });
        api.MapPost("/artifacts/{artifactId:guid}/preview-sessions", async (Guid artifactId, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/artifacts/{artifactId}/preview-sessions"), context.RequestAborted));
    }
}
