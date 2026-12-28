using Microsoft.Net.Http.Headers;
using OurSpace.Content.Application;
using OurSpace.Content.Domain;

namespace OurSpace.Content.Api;

internal static class MediaEndpoints
{
    private const int HeartbeatRequestBytes = 4 * 1024;
    private const int CompletionRequestBytes = 64 * 1024 * 1024;

    public static void MapMediaEndpoints(this RouteGroupBuilder content)
    {
        content.MapPost("/media", async (
            HttpContext context, MediaOperations operations, CancellationToken cancellationToken) =>
        {
            if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var parsed) ||
                parsed.MediaType.Value is not { } mediaType ||
                !MediaPolicy.TryResolveKind(mediaType, out var kind))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status415UnsupportedMediaType,
                    title: "Unsupported media type",
                    detail: "The uploaded media type is not allowed.");
            }

            var maxBytes = MediaPolicy.MaxInputBytes(kind);
            if (context.Request.ContentLength > maxBytes)
                return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Upload too large");
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await context.Request.Body.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > maxBytes)
                    return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Upload too large");
                buffer.Write(chunk, 0, read);
            }

            if (buffer.Length == 0)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["file"] = ["A media file is required."],
                });
            }

            var result = await operations.UploadAsync(kind, mediaType, buffer.ToArray(), cancellationToken);
            return Results.Accepted($"/api/v1/content/media/{result.MediaId}", result);
        });

        content.MapGet("/media/{mediaId:guid}", async (
            Guid mediaId, MediaOperations operations, CancellationToken cancellationToken) =>
            Results.Ok(await operations.GetAsync(mediaId, cancellationToken)));

        content.MapDelete("/media/{mediaId:guid}", async (
            Guid mediaId, MediaOperations operations, CancellationToken cancellationToken) =>
        {
            await operations.DeleteAsync(mediaId, cancellationToken);
            return Results.NoContent();
        });
    }

    public static void MapMediaWorkerEndpoints(this RouteGroupBuilder worker)
    {
        worker.MapPost("/claim", async (MediaOperations operations, CancellationToken cancellationToken) =>
            await operations.ClaimAsync(cancellationToken) is { } claim
                ? Results.Ok(claim)
                : Results.NoContent());

        worker.MapPost("/{jobId:guid}/heartbeat", async (
            Guid jobId, HttpContext context, MediaOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<MediaHeartbeatRequest>(context, HeartbeatRequestBytes);
            if (error is not null) return error;
            if (request!.FencingToken is not { } fencing)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["fencingToken"] = ["Required."] });
            await operations.HeartbeatAsync(jobId, fencing, cancellationToken);
            return Results.Ok(new { cancellationRequested = false });
        });

        worker.MapPost("/{jobId:guid}/completion", async (
            Guid jobId, HttpContext context, MediaOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<MediaCompletionRequest>(context, CompletionRequestBytes);
            if (error is not null) return error;
            if (request!.FencingToken is not { } fencing)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["fencingToken"] = ["Required."] });
            if (request.Succeeded is not { } succeeded)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["succeeded"] = ["Required."] });
            var variants = request.Variants?.Select(item => item is null
                ? new MediaVariantInput(null, null, null, null, null, null)
                : new MediaVariantInput(item.Name, item.ContentType, item.Base64, item.Width, item.Height, item.DurationMs))
                .ToList();
            var result = await operations.CompleteAsync(
                jobId, fencing, succeeded, variants, request.Reason, cancellationToken);
            return Results.Ok(result);
        });
    }

    public static void MapMediaContent(this WebApplication app) =>
        app.MapGet("/post-media/{mediaId:guid}/{variant}", async (
            Guid mediaId, string variant, HttpContext context, MediaOperations operations,
            CancellationToken cancellationToken) =>
        {
            var content = await operations.FindDeliveryAsync(mediaId, variant, cancellationToken);
            if (content is null) return Results.NotFound();
            context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Cross-Origin-Resource-Policy"] = "cross-origin";
            context.Response.Headers.ETag = "\"" + content.Sha256 + "\"";
            return Results.Bytes(content.Bytes, content.ContentType);
        }).AllowAnonymous();
}
