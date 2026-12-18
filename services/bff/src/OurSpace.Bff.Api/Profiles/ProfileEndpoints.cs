using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class ProfileEndpoints
{
    public static void MapBffPublicProfileEndpoints(this WebApplication app)
    {
        app.MapGet("/bff/public/profiles/{handle}", async (string handle, ProfilesBackend profiles, CancellationToken cancellationToken) =>
            await Forward(await profiles.GetPublicProfileAsync(handle, cancellationToken), cancellationToken)).AllowAnonymous();
        app.MapGet("/bff/assets/{assetId:guid}", async (
            Guid assetId, ProfilesBackend profiles, CancellationToken cancellationToken) =>
        {
            using var response = await profiles.GetAssetAsync(assetId, cancellationToken);
            if (!response.IsSuccessStatusCode) return Results.NotFound();
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            return Results.Bytes(bytes, response.Content.Headers.ContentType?.MediaType ?? "image/webp");
        }).AllowAnonymous();
    }

    public static void MapProfileEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/profiles", async (CreateProfileRequest input, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.CreateAsync(context, input), context.RequestAborted));
        api.MapGet("/profiles/me", async (HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.GetMyAsync(context), context.RequestAborted));
        api.MapPut("/profiles/me", async (UpdateProfileRequest input, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.UpdateMyAsync(context, input), context.RequestAborted));
        api.MapPut("/profiles/me/handle", async (HttpContext context, ProfilesBackend profiles) =>
        {
            const int maxBytes = 2 * 1024;
            if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
            if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            using var buffer = new MemoryStream();
            var chunk = new byte[512];
            int read;
            while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
            {
                if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                buffer.Write(chunk, 0, read);
            }

            return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Put, "/api/v1/profiles/me/handle", buffer.ToArray()), context.RequestAborted);
        });
        api.MapGet("/profiles/{id:guid}", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.GetAsync(context, id), context.RequestAborted));
        api.MapGet("/profiles/search", async (string? q, HttpContext context, ProfilesBackend profiles) =>
        {
            if (q is { Length: > 100 })
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["q"] = ["Search query must be at most 100 characters."],
                });
            }

            return await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get,
                "/api/v1/profiles/search?q=" + Uri.EscapeDataString(q ?? string.Empty)), context.RequestAborted);
        });
        api.MapPost("/profiles/summaries", async (HttpContext context, ProfilesBackend profiles) =>
        {
            var (body, error) = await ReadBoundedJsonAsync(context, 16 * 1024, context.RequestAborted);
            if (error is not null) return error;
            return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Post,
                "/api/v1/profiles/summaries", body!), context.RequestAborted);
        });
    }
}
