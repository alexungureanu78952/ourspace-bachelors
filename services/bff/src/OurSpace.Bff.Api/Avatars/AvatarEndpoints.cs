using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class AvatarEndpoints
{
    public static void MapAvatarEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/profiles/{profileId:guid}/avatar", async (Guid profileId, HttpContext context, ProfilesBackend profiles) =>
        {
            const int maxBytes = 5 * 1024 * 1024;
            if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
            {
                if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                buffer.Write(chunk, 0, read);
            }

            if (buffer.Length == 0) return Results.BadRequest(new { error = "An image is required." });
            // The asset worker detects the format from bytes; the request MIME type is never trusted.
            return await Forward(await profiles.SendBytesAsync(context, HttpMethod.Post,
                $"/api/v1/profiles/{profileId}/avatar", buffer.ToArray(), "application/octet-stream"),
                context.RequestAborted);
        });
        api.MapGet("/profiles/{profileId:guid}/avatar-jobs/{jobId:guid}", async (
            Guid profileId, Guid jobId, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get,
                $"/api/v1/profiles/{profileId}/avatar-jobs/{jobId}"), context.RequestAborted));
    }
}
