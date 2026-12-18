using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class BuildEndpoints
{
    public static void MapBuildEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/profiles/{id:guid}/page", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/profiles/{id}/page"), context.RequestAborted));
        api.MapPost("/profiles/{id:guid}/revisions/{revisionId:guid}/build-jobs", async (Guid id, Guid revisionId, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/profiles/{id}/revisions/{revisionId}/build-jobs"), context.RequestAborted));
        api.MapGet("/build-jobs/{jobId:guid}", async (Guid jobId, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/build-jobs/{jobId}"), context.RequestAborted));
        api.MapPost("/build-jobs/{jobId:guid}/cancellation", async (Guid jobId, HttpContext context, ProfilesBackend profiles) =>
            await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/build-jobs/{jobId}/cancellation"), context.RequestAborted));
    }
}
