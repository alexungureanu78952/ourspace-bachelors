using System.Text.Json.Serialization;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProfileSummariesRequest(List<Guid>? OwnerIds);

internal static class ProfileDirectoryEndpoints
{
    private const int SummariesRequestBytes = 16 * 1024;

    public static void MapProfileDirectoryEndpoints(this RouteGroupBuilder profiles)
    {
        profiles.MapGet("/search", async (
            string? q, ProfileDirectoryOperations operations, CancellationToken cancellationToken) =>
        {
            if (q is { Length: > ProfileDirectoryOperations.MaxQueryLength })
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["q"] = [$"Search query must be at most {ProfileDirectoryOperations.MaxQueryLength} characters."],
                });
            }

            return Results.Ok(await operations.SearchAsync(q, cancellationToken));
        });

        profiles.MapPost("/summaries", async (
            HttpContext context, ProfileDirectoryOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<ProfileSummariesRequest>(
                context, SummariesRequestBytes);
            if (error is not null) return error;
            if (request!.OwnerIds is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["ownerIds"] = ["ownerIds is required."],
                });
            }

            if (request.OwnerIds.Count > ProfileDirectoryOperations.MaxSummaries)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["ownerIds"] = [$"At most {ProfileDirectoryOperations.MaxSummaries} owner IDs can be requested."],
                });
            }

            if (request.OwnerIds.Any(id => id == Guid.Empty))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["ownerIds"] = ["Owner IDs must be nonempty."],
                });
            }

            return Results.Ok(await operations.GetSummariesAsync(request.OwnerIds, cancellationToken));
        });
    }
}
