using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AvatarHeartbeatRequest(long? FencingToken);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AvatarCompletionRequest(
    long? FencingToken, bool? Succeeded, string? WebpBase64, int? Width, int? Height,
    string? Sha256, string? Reason);

internal static class AvatarEndpoints
{
    public static void MapCreatorAvatarEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/profiles/{profileId:guid}/avatar", async (
            Guid profileId, HttpContext context, AvatarOperations operations,
            CancellationToken cancellationToken) =>
        {
            const int maxBytes = AvatarOperations.MaxOriginalBytes;
            if (context.Request.ContentLength > maxBytes)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await context.Request.Body.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > maxBytes)
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                buffer.Write(chunk, 0, read);
            }

            if (buffer.Length == 0)
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]> { ["file"] = ["An image is required."] });
            }

            var job = await operations.UploadAsync(profileId, buffer.ToArray(), cancellationToken);
            return job is null
                ? Results.NotFound()
                : Results.Accepted($"/api/v1/profiles/{profileId}/avatar-jobs/{job.JobId}", job);
        });

        api.MapGet("/profiles/{profileId:guid}/avatar-jobs/{jobId:guid}", async (
            Guid profileId, Guid jobId, AvatarOperations operations, CancellationToken cancellationToken) =>
            await operations.GetStatusAsync(profileId, jobId, cancellationToken) is { } job
                ? Results.Ok(job)
                : Results.NotFound());

        api.MapPost("/assets/garbage-collection", async (
            AvatarOperations operations, IOptions<AvatarMaintenanceSettings> settings,
            CancellationToken cancellationToken) =>
        {
            var deleted = await operations.CollectGarbageAsync(
                settings.Value.RetentionHours, cancellationToken);
            return Results.Ok(new { deleted });
        });
    }

    public static void MapAvatarWorkerEndpoints(this RouteGroupBuilder worker)
    {
        worker.MapPost("/claim", async (AvatarOperations operations, CancellationToken cancellationToken) =>
            await operations.ClaimAsync(cancellationToken) is { } claim
                ? Results.Ok(claim)
                : Results.NoContent());

        worker.MapPost("/{jobId:guid}/heartbeat", async (
            Guid jobId, HttpContext context, AvatarOperations operations,
            CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<AvatarHeartbeatRequest>(context, 4 * 1024);
            if (error is not null) return error;
            if (request!.FencingToken is not { } fencing)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["fencingToken"] = ["Required."] });
            await operations.HeartbeatAsync(jobId, fencing, cancellationToken);
            return Results.Ok(new { cancellationRequested = false });
        });

        worker.MapPost("/{jobId:guid}/completion", async (
            Guid jobId, HttpContext context, AvatarOperations operations,
            CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<AvatarCompletionRequest>(context, 4 * 1024 * 1024);
            if (error is not null) return error;
            if (request!.FencingToken is not { } fencing)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["fencingToken"] = ["Required."] });
            if (request.Succeeded is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["succeeded"] = ["Required."] });
            var result = await operations.CompleteAsync(
                jobId, fencing, request.Succeeded.Value, request.WebpBase64, request.Width, request.Height,
                request.Sha256, request.Reason, cancellationToken);
            return Results.Ok(result);
        });
    }

    public static void MapAvatarContent(this WebApplication app) =>
        app.MapGet("/assets/{assetId:guid}", async (
            Guid assetId, HttpContext context, AvatarOperations operations,
            CancellationToken cancellationToken) =>
        {
            var asset = await operations.FindAssetAsync(assetId, cancellationToken);
            if (asset is null) return Results.NotFound();
            context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            // The profile artifact is sandboxed with an opaque origin, so a same-site CORP policy would block
            // its own avatar. The unguessable asset id is the capability; public assets are safe to fetch
            // cross-origin.
            context.Response.Headers["Cross-Origin-Resource-Policy"] = "cross-origin";
            context.Response.Headers.ETag = "\"" + asset.Sha256 + "\"";
            return Results.Bytes(asset.Bytes, asset.ContentType);
        }).AllowAnonymous();
}
