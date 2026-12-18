using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class RevisionEndpoints
{
    public static void MapRevisionEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/profiles/{id:guid}/revisions", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
        {
            const int maxBytes = 128 * 1024; // Same bound as the Profiles API; rejects oversize bodies before forwarding.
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

            return await Forward(await profiles.CreateRevisionAsync(context, id, buffer.ToArray()), context.RequestAborted);
        });
        api.MapGet("/profiles/{id:guid}/revisions", async (Guid id, string? cursor, int? limit, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.ListRevisionsAsync(context, id, cursor, limit), context.RequestAborted));
        api.MapGet("/profiles/{id:guid}/revisions/{revisionId:guid}", async (Guid id, Guid revisionId, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.GetRevisionAsync(context, id, revisionId), context.RequestAborted));
    }
}
