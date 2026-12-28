using System.Globalization;
using OurSpace.Content.Application;

namespace OurSpace.Content.Api;

internal static class PostEndpoints
{
    private const int PostRequestBytes = 16 * 1024;
    private const int AuthorizeRequestBytes = 32 * 1024;

    public static void MapPostEndpoints(this RouteGroupBuilder content)
    {
        content.MapPost("/posts", async (
            HttpContext context, PostOperations operations, CancellationToken cancellationToken) =>
        {
            var idempotencyKey = context.Request.Headers["Idempotency-Key"].ToString();
            if (string.IsNullOrWhiteSpace(idempotencyKey))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["Idempotency-Key"] = ["An Idempotency-Key header is required."],
                });
            }

            var (request, error) = await BoundedJson.ReadAsync<CreatePostRequest>(context, PostRequestBytes);
            if (error is not null) return error;
            var attachments = new List<PostAttachmentInput>();
            if (request!.Attachments is not null)
            {
                foreach (var attachment in request.Attachments)
                {
                    if (attachment?.MediaId is not { } mediaId || mediaId == Guid.Empty)
                    {
                        return Results.ValidationProblem(new Dictionary<string, string[]>
                        {
                            ["attachments"] = ["Each attachment requires a nonempty mediaId."],
                        });
                    }

                    attachments.Add(new PostAttachmentInput(mediaId, attachment.Alt));
                }
            }

            var result = await operations.CreatePostAsync(
                request.Title, request.Body, request.Audience, attachments, idempotencyKey, cancellationToken);
            if (result.Replayed) context.Response.Headers["Idempotency-Replayed"] = "true";
            context.Response.Headers.ETag = ETag(result.Post.Version);
            return Results.Created($"/api/v1/content/posts/{result.Post.Id}", result.Post);
        });

        content.MapGet("/posts/{postId:guid}", async (
            Guid postId, HttpContext context, PostOperations operations, CancellationToken cancellationToken) =>
        {
            var post = await operations.GetPostAsync(postId, cancellationToken);
            context.Response.Headers.ETag = ETag(post.Version);
            return Results.Ok(post);
        });

        content.MapPut("/posts/{postId:guid}", async (
            Guid postId, HttpContext context, PostOperations operations, CancellationToken cancellationToken) =>
        {
            var ifMatch = context.Request.Headers.IfMatch.ToString();
            if (string.IsNullOrWhiteSpace(ifMatch)) return Results.StatusCode(StatusCodes.Status428PreconditionRequired);
            var version = ParseIfMatch(ifMatch);
            if (version is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["If-Match"] = ["If-Match must be a strong entity tag with a numeric version."],
                });
            }

            var (request, error) = await BoundedJson.ReadAsync<UpdatePostRequest>(context, PostRequestBytes);
            if (error is not null) return error;
            var post = await operations.UpdatePostAsync(
                postId, request!.Title, request.Body, request.Audience, version.Value, cancellationToken);
            context.Response.Headers.ETag = ETag(post.Version);
            return Results.Ok(post);
        });

        content.MapDelete("/posts/{postId:guid}", async (
            Guid postId, PostOperations operations, CancellationToken cancellationToken) =>
        {
            await operations.DeletePostAsync(postId, cancellationToken);
            return Results.NoContent();
        });

        content.MapGet("/me/posts", async (
            string? cursor, int? limit, PostOperations operations, CancellationToken cancellationToken) =>
            Results.Ok(await operations.ListMyPostsAsync(cursor, limit, cancellationToken)));

        content.MapGet("/authors/{authorId:guid}/posts", async (
            Guid authorId, string? cursor, int? limit, PostOperations operations, CancellationToken cancellationToken) =>
            Results.Ok(await operations.ListAuthorPostsAsync(authorId, cursor, limit, cancellationToken)));
    }

    public static void MapInternalContentEndpoints(this WebApplication app)
    {
        app.MapPost("/internal/v1/content/posts/authorize", async (
            HttpContext context, PostOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<AuthorizePostsRequest>(context, AuthorizeRequestBytes);
            if (error is not null) return error;
            if (request!.ViewerId is not { } viewerId || viewerId == Guid.Empty)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["viewerId"] = ["A viewer account ID is required."],
                });
            }

            if (request.PostIds is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["postIds"] = ["postIds is required."],
                });
            }

            if (request.PostIds.Count > PostOperations.MaxAuthorizedBatchSize)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["postIds"] = [$"At most {PostOperations.MaxAuthorizedBatchSize} post IDs can be authorized at once."],
                });
            }

            if (request.PostIds.Any(id => id == Guid.Empty))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["postIds"] = ["Post IDs must be nonempty."],
                });
            }

            return Results.Ok(await operations.AuthorizePostsAsync(viewerId, request.PostIds, cancellationToken));
        }).RequireAuthorization(ContentServicePolicy.Name);
    }

    private static string ETag(long version) => "\"" + version.ToString(CultureInfo.InvariantCulture) + "\"";

    private static long? ParseIfMatch(string value)
    {
        var text = value.Trim();
        if (text.StartsWith("W/", StringComparison.Ordinal)) return null;
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var version) && version > 0
            ? version
            : null;
    }
}
