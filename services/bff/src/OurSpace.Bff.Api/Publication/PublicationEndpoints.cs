using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class PublicationEndpoints
{
    public static void MapPublicationEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/profiles/{id:guid}/publication", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/profiles/{id}/publication"), context.RequestAborted));
        api.MapGet("/profiles/{id:guid}/publication/history", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/profiles/{id}/publication/history"), context.RequestAborted));
        api.MapGet("/profiles/{id:guid}/publication/validation", async (Guid id, Guid? artifactId, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get,
                $"/api/v1/profiles/{id}/publication/validation{(artifactId is { } value ? "?artifactId=" + value : string.Empty)}"), context.RequestAborted));
        api.MapPut("/profiles/{id:guid}/publication", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
        {
            const int maxBytes = 4 * 1024;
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

            return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Put, $"/api/v1/profiles/{id}/publication", buffer.ToArray()), context.RequestAborted);
        });
        api.MapPost("/profiles/{id:guid}/publication/restore", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
        {
            const int maxBytes = 4 * 1024;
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

            return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Post, $"/api/v1/profiles/{id}/publication/restore", buffer.ToArray()), context.RequestAborted);
        });
    }
}
