using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class GenerationEndpoints
{
    public static void MapGenerationEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/profiles/{id:guid}/generation-runs", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
        {
            const int maxBytes = 16 * 1024;
            if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
            if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            using var buffer = new MemoryStream();
            var chunk = new byte[4 * 1024];
            int read;
            while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
            {
                if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                buffer.Write(chunk, 0, read);
            }

            return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Post, $"/api/v1/profiles/{id}/generation-runs", buffer.ToArray()), context.RequestAborted);
        });
        api.MapGet("/generation-runs/{runId:guid}", async (Guid runId, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/generation-runs/{runId}"), context.RequestAborted));
        api.MapPost("/generation-runs/{runId:guid}/cancellation", async (Guid runId, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/generation-runs/{runId}/cancellation"), context.RequestAborted));
    }
}
