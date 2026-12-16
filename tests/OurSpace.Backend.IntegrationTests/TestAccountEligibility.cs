extern alias BffApi;
using OurSpace.Hosting;

namespace OurSpace.Backend.IntegrationTests;

// Test-only eligibility fakes. Production hosts always register the real HTTP adapters.
internal sealed class TestProfilesAccountEligibilityService
    : OurSpace.Profiles.Application.IAccountEligibilityService
{
    public OurSpace.Profiles.Application.AccountEligibilityOutcome Outcome { get; set; } =
        OurSpace.Profiles.Application.AccountEligibilityOutcome.Eligible;
    public int Calls { get; private set; }
    public Guid? LastAccountId { get; private set; }
    public long? LastAccountVersion { get; private set; }

    public Task<OurSpace.Profiles.Application.AccountEligibilityOutcome> CheckAsync(
        Guid accountId, long accountVersion, CancellationToken cancellationToken)
    {
        Calls++;
        LastAccountId = accountId;
        LastAccountVersion = accountVersion;
        return Task.FromResult(Outcome);
    }
}

internal sealed class BffEligibilityOutage
{
    public bool Active { get; set; }
}

/// <summary>Real HTTP eligibility adapter with a test-controlled outage switch for the browser scenario.</summary>
internal sealed class TestBffAccountEligibilityService : BffApi::OurSpace.Bff.Api.IAccountEligibilityService
{
    private readonly BffApi::OurSpace.Bff.Api.IdentityAccountEligibilityService inner;
    private readonly BffEligibilityOutage outage;

    public TestBffAccountEligibilityService(IAccountEligibilityTransport transport, BffEligibilityOutage outage)
    {
        inner = new BffApi::OurSpace.Bff.Api.IdentityAccountEligibilityService(transport);
        this.outage = outage;
    }

    public Task<BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome> CheckAsync(
        Guid accountId, long accountVersion, CancellationToken cancellationToken) =>
        outage.Active
            ? Task.FromResult(BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome.Unavailable)
            : inner.CheckAsync(accountId, accountVersion, cancellationToken);
}
