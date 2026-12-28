using System.Net.Http.Headers;
using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class PostEndpoints
{
    private const int PostRequestBytes = 16 * 1024;
    private const int MaxMediaUploadBytes = 50 * 1024 * 1024;

    public static void MapBffPublicMediaEndpoints(this WebApplication app)
    {
        app.MapGet("/bff/post-media/{mediaId:guid}/{variant}", async (
            Guid mediaId, string variant, ContentServiceBackend content, CancellationToken cancellationToken) =>
        {
            if (variant.Length > 16 || variant.Any(character => !char.IsAsciiLetterOrDigit(character)))
                return Results.NotFound();
            using var response = await content.GetPublicMediaAsync(mediaId, variant, cancellationToken);
            if (response is null || !response.IsSuccessStatusCode) return Results.NotFound();
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var type = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
            return Results.Bytes(bytes, type);
        }).AllowAnonymous();
    }

    public static void MapPostEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/posts/media", async (HttpContext context, ContentServiceBackend content) =>
        {
            if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var mediaType) ||
                string.IsNullOrEmpty(mediaType.MediaType))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status415UnsupportedMediaType,
                    title: "Unsupported media type");
            }

            if (context.Request.ContentLength > MaxMediaUploadBytes)
                return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Upload too large");
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
            {
                if (buffer.Length + read > MaxMediaUploadBytes)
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

            return await Forward(await content.SendRawAsync(context, HttpMethod.Post,
                "/api/v1/content/media", buffer.ToArray(), mediaType.MediaType), context.RequestAborted);
        });
        api.MapGet("/posts/media/{mediaId:guid}", async (Guid mediaId, HttpContext context, ContentServiceBackend content) =>
            await Forward(await content.SendBodylessAsync(context, HttpMethod.Get,
                $"/api/v1/content/media/{mediaId}"), context.RequestAborted));
        api.MapDelete("/posts/media/{mediaId:guid}", async (Guid mediaId, HttpContext context, ContentServiceBackend content) =>
            await Forward(await content.SendBodylessAsync(context, HttpMethod.Delete,
                $"/api/v1/content/media/{mediaId}"), context.RequestAborted));
        api.MapPost("/posts", async (HttpContext context, ContentServiceBackend content) =>
        {
            var key = context.Request.Headers["Idempotency-Key"].ToString();
            if (string.IsNullOrWhiteSpace(key) || key.Length > 128)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["Idempotency-Key"] = ["A valid Idempotency-Key header is required."],
                });
            }

            var (body, error) = await ReadBoundedJsonAsync(context, PostRequestBytes, context.RequestAborted);
            if (error is not null) return error;
            return await Forward(await content.SendJsonAsync(context, HttpMethod.Post,
                "/api/v1/content/posts", body!, idempotencyKey: key), context.RequestAborted);
        });
        api.MapGet("/posts/{postId:guid}", async (Guid postId, HttpContext context, ContentServiceBackend content) =>
            await Forward(await content.SendBodylessAsync(context, HttpMethod.Get,
                $"/api/v1/content/posts/{postId}"), context.RequestAborted));
        api.MapPut("/posts/{postId:guid}", async (Guid postId, HttpContext context, ContentServiceBackend content) =>
        {
            var ifMatch = context.Request.Headers.IfMatch.ToString();
            if (string.IsNullOrWhiteSpace(ifMatch))
                return Results.StatusCode(StatusCodes.Status428PreconditionRequired);
            var (body, error) = await ReadBoundedJsonAsync(context, PostRequestBytes, context.RequestAborted);
            if (error is not null) return error;
            return await Forward(await content.SendJsonAsync(context, HttpMethod.Put,
                $"/api/v1/content/posts/{postId}", body!, ifMatch: ifMatch), context.RequestAborted);
        });
        api.MapDelete("/posts/{postId:guid}", async (Guid postId, HttpContext context, ContentServiceBackend content) =>
            await Forward(await content.SendBodylessAsync(context, HttpMethod.Delete,
                $"/api/v1/content/posts/{postId}"), context.RequestAborted));
        api.MapGet("/posts/me", async (string? cursor, int? limit, HttpContext context, ContentServiceBackend content) =>
        {
            var query = BuildPageQuery(cursor, limit);
            if (query.Error is not null) return query.Error;
            return await Forward(await content.SendBodylessAsync(context, HttpMethod.Get,
                "/api/v1/content/me/posts" + query.Value), context.RequestAborted);
        });
        api.MapGet("/authors/{authorId:guid}/posts", async (
            Guid authorId, string? cursor, int? limit, HttpContext context, ContentServiceBackend content) =>
        {
            var query = BuildPageQuery(cursor, limit);
            if (query.Error is not null) return query.Error;
            return await Forward(await content.SendBodylessAsync(context, HttpMethod.Get,
                $"/api/v1/content/authors/{authorId}/posts" + query.Value), context.RequestAborted);
        });
    }

    private static (string Value, IResult? Error) BuildPageQuery(string? cursor, int? limit)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(cursor))
        {
            if (cursor.Length > 128)
            {
                return (string.Empty, Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["cursor"] = ["Cursor is too long."],
                }));
            }

            parts.Add("cursor=" + Uri.EscapeDataString(cursor));
        }

        if (limit is not null) parts.Add("limit=" + limit.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return (parts.Count == 0 ? string.Empty : "?" + string.Join('&', parts), null);
    }
}
