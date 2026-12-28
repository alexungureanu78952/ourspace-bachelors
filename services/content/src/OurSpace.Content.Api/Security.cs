using System.Globalization;
using System.Security.Claims;
using OurSpace.Content.Application;
using OurSpace.Hosting;

namespace OurSpace.Content.Api;

public sealed class AuthenticationSettings
{
    public string Authority { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
}

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid? UserId =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } principal &&
        Guid.TryParse(principal.FindFirst("sub")?.Value, out var id) && id != Guid.Empty
            ? id
            : null;

    public long? AccountVersion =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } principal &&
        long.TryParse(principal.FindFirst(ServiceAuthentication.AccountVersionClaim)?.Value,
            NumberStyles.None, CultureInfo.InvariantCulture, out var version) && version > 0
            ? version
            : null;
}

public static class ContentWorkerPolicy
{
    public const string Name = "ContentMediaWorker";

    public static bool IsWorker(ClaimsPrincipal user)
    {
        var subject = user.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(subject) || Guid.TryParse(subject, out _)) return false;
        if (user.FindFirst("client_id")?.Value != ServiceAuthentication.WorkerClientId) return false;
        return user.FindAll("scope")
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(ServiceAuthentication.ContentWorkerScope, StringComparer.Ordinal);
    }
}

public static class ContentServicePolicy
{
    public const string Name = "ContentFeedServiceAuthorization";

    public static bool IsServiceClient(ClaimsPrincipal user)
    {
        var clientId = user.FindFirst("client_id")?.Value;
        if (string.IsNullOrEmpty(clientId) || user.FindFirst("sub")?.Value != clientId) return false;
        if (clientId is not (ServiceAuthentication.FeedServiceClientId or ServiceAuthentication.MessagingServiceClientId))
            return false;
        return user.FindAll("scope")
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(ServiceAuthentication.ContentFeedScope, StringComparer.Ordinal);
    }
}
