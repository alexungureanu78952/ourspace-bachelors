namespace OurSpace.Profiles.Application;

public enum AccountEligibilityOutcome
{
    Eligible,
    Ineligible,
    Missing,
    Unavailable,
}

/// <summary>
/// Authoritative account-eligibility port for private Profiles operations. Production uses Identity's
/// internal endpoint; test hosts explicitly replace this port with a fake.
/// </summary>
public interface IAccountEligibilityService
{
    Task<AccountEligibilityOutcome> CheckAsync(Guid accountId, long accountVersion, CancellationToken cancellationToken);
}
