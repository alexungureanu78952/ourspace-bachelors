using OurSpace.Hosting;

namespace OurSpace.Bff.Api;

public enum AccountEligibilityOutcome
{
    Eligible,
    Ineligible,
    Missing,
    Unavailable,
}

/// <summary>
/// Authoritative account-eligibility port for BFF session checks. Production uses Identity's internal
/// endpoint; test hosts explicitly replace this port with a fake.
/// </summary>
public interface IAccountEligibilityService
{
    Task<AccountEligibilityOutcome> CheckAsync(Guid accountId, long accountVersion, CancellationToken cancellationToken);
}

/// <summary>Adapts Identity's internal eligibility endpoint to the BFF application port.</summary>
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
