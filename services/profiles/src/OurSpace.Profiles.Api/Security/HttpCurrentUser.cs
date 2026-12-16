using System.Globalization;
using OurSpace.Hosting;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api.Security;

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

    public bool IsInRole(string role) =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } principal &&
        (principal.HasClaim("role", role) || principal.HasClaim(System.Security.Claims.ClaimTypes.Role, role));
}
