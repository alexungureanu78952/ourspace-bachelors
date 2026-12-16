using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OurSpace.Hosting;
using OurSpace.Identity.Infrastructure;

namespace OurSpace.Identity.Api;

/// <summary>Minimal internal eligibility contract used by Profiles and BFF service clients.</summary>
[ApiController]
public sealed class InternalAccountEligibilityController(IdentityStoreContext database) : ControllerBase
{
    public const string Policy = "AccountEligibilityService";

    [HttpGet("/internal/v1/accounts/{accountId:guid}/eligibility")]
    [Authorize(Policy = Policy)]
    public async Task<IActionResult> Get(
        Guid accountId, [FromQuery] long? accountVersion, CancellationToken cancellationToken)
    {
        if (accountVersion is not > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["accountVersion"] = ["A positive account version is required."],
            }));
        }

        var account = await database.Users.AsNoTracking()
            .Where(user => user.Id == accountId)
            .Select(user => new { user.Status, user.AccountVersion, user.EmailConfirmed })
            .SingleOrDefaultAsync(cancellationToken);
        if (account is null) return NotFound();

        var eligible = AccountLifecycle.IsEligible(
            account.Status, account.EmailConfirmed, account.AccountVersion, accountVersion.Value);
        return Ok(new AccountEligibilitySnapshot(
            accountId, account.Status.ToString(), account.AccountVersion, eligible));
    }
}
