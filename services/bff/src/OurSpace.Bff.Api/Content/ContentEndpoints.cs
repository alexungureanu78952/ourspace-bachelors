using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class ContentEndpoints
{
    public static void MapContentEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/profiles/{id:guid}/content", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/profiles/{id}/content"), context.RequestAborted));
        api.MapPut("/profiles/{id:guid}/content", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
        {
            const int maxBytes = 128 * 1024; // Same bound as the Profiles API.
            if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
            if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
            {
                if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                buffer.Write(chunk, 0, read);
            }

            return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Put, $"/api/v1/profiles/{id}/content", buffer.ToArray()), context.RequestAborted);
        });
    }
}
