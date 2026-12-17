using OurSpace.Hosting;
using OurSpace.SocialGraph.Application;

namespace OurSpace.SocialGraph.Infrastructure;

public sealed class IdentityAccountClient(IAccountEligibilityTransport transport) : IIdentityAccountClient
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

    public async Task<RemoteAccountLookup> GetStatusAsync(Guid accountId, CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await transport.GetStatusAsync(accountId, cancellationToken);
            return snapshot is null
                ? new RemoteAccountLookup(RemoteAccountLookupOutcome.Missing, null)
                : new RemoteAccountLookup(RemoteAccountLookupOutcome.Found,
                    new RemoteAccountStatus(snapshot.AccountId, snapshot.Status, snapshot.Version, snapshot.Eligible));
        }
        catch (AccountEligibilityUnavailableException)
        {
            return new RemoteAccountLookup(RemoteAccountLookupOutcome.Unavailable, null);
        }
    }
}
