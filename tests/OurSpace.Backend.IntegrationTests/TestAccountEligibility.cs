extern alias BffApi;

namespace OurSpace.Backend.IntegrationTests;

// Test-only eligibility fakes. Production hosts always register the real HTTP adapters.
internal sealed class TestProfilesAccountEligibilityService
    : OurSpace.Profiles.Application.IAccountEligibilityService
{
    public OurSpace.Profiles.Application.AccountEligibilityOutcome Outcome { get; set; } =
        OurSpace.Profiles.Application.AccountEligibilityOutcome.Eligible;

    public Task<OurSpace.Profiles.Application.AccountEligibilityOutcome> CheckAsync(
        Guid accountId, long accountVersion, CancellationToken cancellationToken) =>
        Task.FromResult(Outcome);
}

internal sealed class TestBffAccountEligibilityService : BffApi::OurSpace.Bff.Api.IAccountEligibilityService
{
    public BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome Outcome { get; set; } =
        BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome.Eligible;

    public Task<BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome> CheckAsync(
        Guid accountId, long accountVersion, CancellationToken cancellationToken) =>
        Task.FromResult(Outcome);
}
