using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class SocialGraphEndpoints
{
    public static void MapSocialGraphEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/social-graph/friend-requests/incoming", async (HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/social-graph/friend-requests/incoming"), context.RequestAborted));
        api.MapGet("/social-graph/friend-requests/outgoing", async (HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/social-graph/friend-requests/outgoing"), context.RequestAborted));
        api.MapPost("/social-graph/friend-requests", async (HttpContext context, SocialGraphBackend graph) =>
        {
            var (body, error) = await ReadBoundedJsonAsync(context, 2 * 1024, context.RequestAborted);
            if (error is not null) return error;
            return await Forward(await graph.SendJsonAsync(context, HttpMethod.Post,
                "/api/v1/social-graph/friend-requests", body!), context.RequestAborted);
        });
        api.MapPost("/social-graph/friend-requests/{requestId:guid}/accept", async (Guid requestId, HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/social-graph/friend-requests/{requestId}/accept"), context.RequestAborted));
        api.MapPost("/social-graph/friend-requests/{requestId:guid}/decline", async (Guid requestId, HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/social-graph/friend-requests/{requestId}/decline"), context.RequestAborted));
        api.MapPost("/social-graph/friend-requests/{requestId:guid}/cancel", async (Guid requestId, HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/social-graph/friend-requests/{requestId}/cancel"), context.RequestAborted));
        api.MapGet("/social-graph/friends", async (HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/social-graph/friends"), context.RequestAborted));
        api.MapDelete("/social-graph/friends/{friendId:guid}", async (Guid friendId, HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Delete, $"/api/v1/social-graph/friends/{friendId}"), context.RequestAborted));
        api.MapGet("/social-graph/blocks", async (HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/social-graph/blocks"), context.RequestAborted));
        api.MapPost("/social-graph/blocks/{blockedId:guid}", async (Guid blockedId, HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/social-graph/blocks/{blockedId}"), context.RequestAborted));
        api.MapDelete("/social-graph/blocks/{blockedId:guid}", async (Guid blockedId, HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Delete, $"/api/v1/social-graph/blocks/{blockedId}"), context.RequestAborted));
        api.MapGet("/social-graph/relationships/{otherId:guid}", async (Guid otherId, HttpContext context, SocialGraphBackend graph) =>
            await Forward(await graph.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/social-graph/relationships/{otherId}"), context.RequestAborted));
        api.MapPost("/social-graph/relationships/batch", async (HttpContext context, SocialGraphBackend graph) =>
        {
            var (body, error) = await ReadBoundedJsonAsync(context, 16 * 1024, context.RequestAborted);
            if (error is not null) return error;
            return await Forward(await graph.SendJsonAsync(context, HttpMethod.Post,
                "/api/v1/social-graph/relationships/batch", body!), context.RequestAborted);
        });
    }
}
