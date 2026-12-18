using System.Text.Json.Serialization;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArtifactRevocationRequest(string? Reason);

internal static class ArtifactEndpoints
{
    public static void MapArtifactEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/artifacts/{artifactId:guid}/revocation", async (
            Guid artifactId, HttpContext context, ArtifactOperations operations,
            CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<ArtifactRevocationRequest>(context, 8 * 1024);
            if (error is not null) return error;
            if (string.IsNullOrWhiteSpace(request!.Reason))
            {
                return Results.ValidationProblem(
                    new Dictionary<string, string[]> { ["reason"] = ["A revocation reason is required."] });
            }

            var revocation = await operations.RevokeAsync(artifactId, request.Reason, cancellationToken);
            return revocation is null ? Results.NotFound() : Results.Ok(revocation);
        });
    }
}
