using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using OurSpace.Bff.Infrastructure;
using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class AccountEndpoints
{
    public static void MapBffPublicAccountEndpoints(this WebApplication app)
    {
        app.MapGet("/health/ready", async (SessionDbContext database, CancellationToken cancellationToken) =>
            await database.Database.CanConnectAsync(cancellationToken) ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503));
        app.MapGet("/health/live", () => Results.Ok(new { status = "alive" }));
        app.MapGet("/bff/account/delete", (string? locale, IOptions<BffSettings> settings) =>
        {
            var target = settings.Value.Authority.TrimEnd('/') + "/account/delete";
            if (locale is "en" or "ro") target += "?locale=" + locale;
            return Results.Redirect(target, permanent: false);
        });
        app.MapGet("/bff/login", (string? returnUrl, HttpContext context) =>
        {
            var props = new AuthenticationProperties { RedirectUri = LocalPath(returnUrl) ? returnUrl : "/" };
            if (context.Request.Cookies.TryGetValue("locale", out var locale) && locale == "ro")
                props.Parameters["ui_locales"] = "ro";
            return Results.Challenge(props, [OpenIdConnectDefaults.AuthenticationScheme]);
        });
    }

    public static void MapBffAccountEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/me", (HttpContext context) => Results.Ok(new
        {
            userId = context.User.FindFirst("sub")?.Value,
            name = context.User.FindFirst("name")?.Value,
        }));
        api.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) => Results.Ok(new { token = antiforgery.GetAndStoreTokens(context).RequestToken }));
        api.MapPost("/logout", () => Results.SignOut(new AuthenticationProperties { RedirectUri = "/" },
            [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]));
    }
}
