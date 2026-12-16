using OurSpace.Hosting;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api.Security;

/// <summary>Adapts Identity's internal eligibility endpoint to the Profiles application port.</summary>
public sealed class IdentityAccountEligibilityService(IAccountEligibilityTransport transport) : IAccountEligibilityService
{
    public async Task<AccountEligibilityOutcome> CheckAsync(
        Guid accountId, long accountVersion, CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await transport.GetAsync(accountId, accountVersion, cancellationToken);
            if (snapshot is null) return AccountEligibilityOutcome.Missing;
            return snapshot.Eligible ? AccountEligibilityOutcome.Eligible : AccountEligibilityOutcome.Ineligible;
        }
        catch (AccountEligibilityUnavailableException)
        {
            return AccountEligibilityOutcome.Unavailable;
        }
    }
}
