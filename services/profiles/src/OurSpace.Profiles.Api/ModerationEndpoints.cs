using System.Text.Json.Serialization;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModerationDecisionRequest(bool? Approve, string? Notes);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModerationCompletionRequest(
    long? FencingToken, bool? Approved, string? Provider, string? Model, List<string>? Categories, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModerationAppealRequest(string? Notes);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModerationHeartbeatRequest(long? FencingToken);

internal static class ModerationEndpoints
{
    public static void MapCreatorModerationEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/moderation/access", async (ModerationOperations operations, CancellationToken cancellationToken) =>
            Results.Ok(new { moderator = await operations.IsModeratorAsync(cancellationToken) }));

        api.MapGet("/moderation/reviews", async (ModerationOperations operations, CancellationToken cancellationToken) =>
            await operations.ListAsync(cancellationToken) is { } reviews
                ? Results.Ok(reviews)
                : Results.NotFound());

        api.MapGet("/moderation/reviews/{reviewId:guid}", async (
            Guid reviewId, ModerationOperations operations, CancellationToken cancellationToken) =>
            await operations.GetDetailAsync(reviewId, cancellationToken) is { } detail
                ? Results.Ok(detail)
                : Results.NotFound());

        api.MapPost("/moderation/reviews/{reviewId:guid}/appeal", async (
            Guid reviewId, ModerationAppealRequest request, ModerationOperations operations,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Notes))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["notes"] = ["Required."] });
            var review = await operations.AppealAsync(reviewId, request.Notes, cancellationToken);
            return review is null ? Results.NotFound() : Results.Ok(review);
        });

        api.MapPost("/moderation/reviews/{reviewId:guid}/decision", async (
            Guid reviewId, ModerationDecisionRequest request, ModerationOperations operations,
            CancellationToken cancellationToken) =>
        {
            if (request.Approve is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["approve"] = ["Required."] });
            var review = await operations.DecideAsync(reviewId, request.Approve.Value, request.Notes, cancellationToken);
            return review is null ? Results.NotFound() : Results.Ok(review);
        });
    }

    public static void MapModerationWorkerEndpoints(this RouteGroupBuilder worker)
    {
        worker.MapPost("/claim", async (ModerationOperations operations, CancellationToken cancellationToken) =>
            await operations.ClaimAsync(cancellationToken) is { } claim
                ? Results.Ok(claim)
                : Results.NoContent());

        worker.MapPost("/{reviewId:guid}/heartbeat", async (
            Guid reviewId, HttpContext context, ModerationOperations operations,
            CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<ModerationHeartbeatRequest>(context, 4 * 1024);
            if (error is not null) return error;
            if (request!.FencingToken is not { } fencing)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["fencingToken"] = ["Required."] });
            await operations.HeartbeatAsync(reviewId, fencing, cancellationToken);
            return Results.Ok(new { cancellationRequested = false });
        });

        worker.MapPost("/{reviewId:guid}/completion", async (
            Guid reviewId, HttpContext context, ModerationOperations operations,
            CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<ModerationCompletionRequest>(context, 16 * 1024);
            if (error is not null) return error;
            if (request!.FencingToken is not { } fencing)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["fencingToken"] = ["Required."] });
            await operations.CompleteAiAsync(
                reviewId, fencing, request.Approved, request.Provider ?? string.Empty,
                request.Model ?? string.Empty, string.Join(", ", request.Categories ?? []),
                request.Reason ?? string.Empty, cancellationToken);
            return Results.Ok();
        });
    }
}
