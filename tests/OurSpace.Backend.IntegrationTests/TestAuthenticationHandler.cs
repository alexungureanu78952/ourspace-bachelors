using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace OurSpace.Backend.IntegrationTests;

// Compiled into tests only. There is no production header or configuration switch for this handler.
internal sealed class TestAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    internal const string SchemeName = "TestIdentity";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var client = Request.Headers["X-Test-Client"].ToString();
        if (!string.IsNullOrEmpty(client))
        {
            // Shape of an OpenIddict client-credentials access token: subject and client_id are the client.
            var service = new ClaimsIdentity(
                [new Claim("sub", client), new Claim("client_id", client), new Claim("scope", Request.Headers["X-Test-Scope"].ToString())],
                SchemeName);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(service), SchemeName)));
        }

        var subject = Request.Headers["X-Test-User"].ToString();
        if (string.IsNullOrEmpty(subject))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new List<Claim>
        {
            new("sub", subject),
            new("scope", Request.Headers["X-Test-Scope"].ToString() is { Length: > 0 } scope
                ? scope
                : "ourspace.profiles ourspace.social-graph"),
        };
        var version = Request.Headers["X-Test-Account-Version"].ToString();
        if (!string.Equals(version, "omit", StringComparison.OrdinalIgnoreCase))
            claims.Add(new Claim("ourspace:account_version", string.IsNullOrEmpty(version) ? "1" : version));
        var role = Request.Headers["X-Test-Role"].ToString();
        if (!string.IsNullOrEmpty(role)) claims.Add(new Claim("role", role));
        var identity = new ClaimsIdentity(claims, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
