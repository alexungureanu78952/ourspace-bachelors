using System.Globalization;
using Microsoft.AspNetCore.Antiforgery;
using OurSpace.Hosting;
using static OurSpace.Bff.Api.BffEndpointHelpers;

namespace OurSpace.Bff.Api;

internal static class BffApiFilters
{
    public static void AddBffApiFilters(this RouteGroupBuilder api)
    {
        api.AddEndpointFilter(async (context, next) =>
        {
            var path = context.HttpContext.Request.Path;
            if (path.Equals("/bff/csrf", StringComparison.OrdinalIgnoreCase) ||
                path.Equals("/bff/logout", StringComparison.OrdinalIgnoreCase))
            {
                return await next(context);
            }

            var user = context.HttpContext.User;
            var userIdValue = user.FindFirst("sub")?.Value;
            var versionValue = user.FindFirst(ServiceAuthentication.AccountVersionClaim)?.Value;
            if (!Guid.TryParse(userIdValue, out var userId) || userId == Guid.Empty ||
                !long.TryParse(versionValue, NumberStyles.None, CultureInfo.InvariantCulture, out var accountVersion) ||
                accountVersion < 1)
            {
                await RemoveBffSessionAsync(context.HttpContext);
                return Results.Unauthorized();
            }

            var eligibility = context.HttpContext.RequestServices.GetRequiredService<IAccountEligibilityService>();
            var outcome = await eligibility.CheckAsync(userId, accountVersion, context.HttpContext.RequestAborted);
            if (outcome == AccountEligibilityOutcome.Unavailable)
            {
                // Keep the otherwise-valid session; a transient authority outage must not sign the account out.
                return Results.Problem(
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Account eligibility unavailable",
                    detail: "Account eligibility could not be verified. Try again shortly.");
            }

            if (outcome != AccountEligibilityOutcome.Eligible)
            {
                await RemoveBffSessionAsync(context.HttpContext);
                return Results.Unauthorized();
            }

            return await next(context);
        });
        api.AddEndpointFilter(async (context, next) =>
        {
            if (!HttpMethods.IsGet(context.HttpContext.Request.Method))
            {
                try { await context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context.HttpContext); }
                catch (AntiforgeryValidationException) { return Results.BadRequest(new { error = "Invalid CSRF token." }); }
            }
            return await next(context);
        });
    }
}
