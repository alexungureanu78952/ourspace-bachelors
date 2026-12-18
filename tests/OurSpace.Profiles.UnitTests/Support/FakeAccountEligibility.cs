using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.UnitTests;

internal sealed class FakeAccountEligibility : IAccountEligibilityService
{
    public AccountEligibilityOutcome Outcome { get; set; } = AccountEligibilityOutcome.Eligible;
    public int Calls { get; private set; }

    public Task<AccountEligibilityOutcome> CheckAsync(
        Guid accountId, long accountVersion, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Outcome);
    }
}
