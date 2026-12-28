using System.Security.Claims;
using OurSpace.Hosting;

namespace OurSpace.SocialGraph.Api;

/// <summary>
/// Service-to-service authorization for internal social-graph contracts. Only reserved internal service clients
/// presenting the social-graph authorization scope may read authoritative relationship/block state.
/// </summary>
public static class ServiceAuthorizationPolicy
{
    public const string Name = "SocialGraphServiceAuthorization";

    public static bool IsServiceClient(ClaimsPrincipal user)
    {
        var clientId = user.FindFirst("client_id")?.Value;
        if (string.IsNullOrEmpty(clientId) || user.FindFirst("sub")?.Value != clientId) return false;
        if (clientId is not (ServiceAuthentication.ContentServiceClientId
            or ServiceAuthentication.FeedServiceClientId
            or ServiceAuthentication.MessagingServiceClientId))
        {
            return false;
        }

        return user.FindAll("scope")
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(ServiceAuthentication.SocialGraphAuthorizationScope, StringComparer.Ordinal);
    }
}
