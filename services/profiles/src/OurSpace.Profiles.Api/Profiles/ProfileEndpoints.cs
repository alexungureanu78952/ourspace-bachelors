using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

internal static class ProfileEndpoints
{
    public static void MapProfileEndpoints(this RouteGroupBuilder profiles)
    {
        profiles.MapPost("/", async (CreateProfileRequest request, ProfileOperations operations, CancellationToken cancellationToken) =>
        {
            if (request.DisplayName is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["displayName"] = ["Display name is required."] });
            }

            var profile = await operations.CreateAsync(
                request.DisplayName, request.Bio ?? string.Empty, request.Handle, cancellationToken);
            return Results.Created($"/api/v1/profiles/{profile.Id}", profile);
        });
        profiles.MapGet("/me", async (ProfileOperations operations, CancellationToken cancellationToken) =>
        {
            var profile = await operations.GetMyAsync(cancellationToken);
            return profile is null ? Results.NotFound() : Results.Ok(profile);
        });
        profiles.MapPut("/me", async (UpdateProfileRequest request, ProfileOperations operations, CancellationToken cancellationToken) =>
        {
            if (request.DisplayName is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["displayName"] = ["Display name is required."] });
            }

            var profile = await operations.UpdateMyAsync(
                request.DisplayName, request.Bio ?? string.Empty, request.Handle, cancellationToken);
            return profile is null ? Results.NotFound() : Results.Ok(profile);
        });
        profiles.MapPut("/me/handle", async (UpdateHandleRequest request, ProfileOperations operations, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Handle))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["handle"] = ["Username is required."] });
            }

            var profile = await operations.UpdateHandleAsync(request.Handle, cancellationToken);
            return profile is null ? Results.NotFound() : Results.Ok(profile);
        });
        profiles.MapGet("/{profileId:guid}", async (Guid profileId, ProfileOperations operations, CancellationToken cancellationToken) =>
        {
            var profile = await operations.GetAsync(profileId, cancellationToken);
            return profile is null ? Results.NotFound() : Results.Ok(profile);
        });
    }
}
