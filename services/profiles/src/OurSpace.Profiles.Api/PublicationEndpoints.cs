using System.Globalization;
using System.Text.Json.Serialization;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublicationRequest(Guid? ArtifactId, bool AcceptWarnings, bool AcceptModeration);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RestorePublicationRequest(Guid? ArtifactId);

internal static class PublicationEndpoints
{
    public static void MapCreatorPublicationEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/profiles/{profileId:guid}/publication", async (
            Guid profileId, HttpContext context, PublicationOperations operations, CancellationToken cancellationToken) =>
        {
            var publication = await operations.GetAsync(profileId, cancellationToken);
            if (publication is null) return Results.NotFound();
            context.Response.Headers.ETag = ETag(publication.Version);
            return Results.Ok(publication);
        });

        api.MapGet("/profiles/{profileId:guid}/publication/history", async (
            Guid profileId, PublicationOperations operations, CancellationToken cancellationToken) =>
            await operations.HistoryAsync(profileId, cancellationToken) is { } history
                ? Results.Ok(history)
                : Results.NotFound());

        api.MapGet("/profiles/{profileId:guid}/publication/validation", async (
            Guid profileId, Guid? artifactId, PublicationOperations operations, CancellationToken cancellationToken) =>
            await operations.ValidateAsync(profileId, artifactId, cancellationToken) is { } report
                ? Results.Ok(report)
                : Results.NotFound());

        api.MapPut("/profiles/{profileId:guid}/publication", async (
            Guid profileId, HttpContext context, PublicationOperations operations, CancellationToken cancellationToken) =>
        {
            var version = ParseIfMatch(context.Request.Headers.IfMatch.ToString());
            if (version is null) return Results.StatusCode(StatusCodes.Status428PreconditionRequired);
            var (request, error) = await BoundedJson.ReadAsync<PublicationRequest>(context, 4 * 1024);
            if (error is not null) return error;

            var publication = await operations.SetAsync(
                profileId, request!.ArtifactId, version.Value, request.AcceptWarnings, request.AcceptModeration,
                cancellationToken);
            if (publication is null) return Results.NotFound();
            context.Response.Headers.ETag = ETag(publication.Version);
            return Results.Ok(publication);
        });

        api.MapPost("/profiles/{profileId:guid}/publication/restore", async (
            Guid profileId, HttpContext context, PublicationOperations operations, CancellationToken cancellationToken) =>
        {
            var version = ParseIfMatch(context.Request.Headers.IfMatch.ToString());
            if (version is null) return Results.StatusCode(StatusCodes.Status428PreconditionRequired);
            var (request, error) = await BoundedJson.ReadAsync<RestorePublicationRequest>(context, 4 * 1024);
            if (error is not null) return error;
            if (request!.ArtifactId is not { } artifactId)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["artifactId"] = ["Required."] });
            }

            var result = await operations.RestoreAsync(profileId, artifactId, version.Value, cancellationToken);
            if (result is null) return Results.NotFound();
            if (result.RenderJob is { } job)
            {
                return Results.Accepted($"/api/v1/build-jobs/{job.Id}", new { jobId = job.Id, status = "rendering" });
            }

            context.Response.Headers.ETag = ETag(result.Publication!.Version);
            return Results.Ok(result.Publication);
        });
    }

    private static string ETag(int version) => "\"" + version.ToString(CultureInfo.InvariantCulture) + "\"";

    private static int? ParseIfMatch(string value)
    {
        var text = value.Trim();
        if (text.StartsWith("W/", StringComparison.Ordinal)) return null;
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var version) && version > 0
            ? version
            : null;
    }
}
