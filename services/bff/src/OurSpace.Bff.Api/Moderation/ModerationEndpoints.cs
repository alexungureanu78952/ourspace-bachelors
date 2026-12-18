using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class ModerationEndpoints
{
    public static void MapModerationEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/moderation/access", async (HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/moderation/access"), context.RequestAborted));
        api.MapGet("/moderation/reviews", async (HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/moderation/reviews"), context.RequestAborted));
        api.MapGet("/moderation/reviews/{reviewId:guid}", async (Guid reviewId, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/moderation/reviews/{reviewId}"), context.RequestAborted));
        api.MapPost("/moderation/reviews/{reviewId:guid}/appeal", async (Guid reviewId, HttpContext context, ProfilesBackend profiles) =>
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
                $"/api/v1/moderation/reviews/{reviewId}/appeal", buffer.ToArray()), context.RequestAborted);
        });
        api.MapPost("/moderation/reviews/{reviewId:guid}/decision", async (Guid reviewId, HttpContext context, ProfilesBackend profiles) =>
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
                $"/api/v1/moderation/reviews/{reviewId}/decision", buffer.ToArray()), context.RequestAborted);
        });
    }
}
