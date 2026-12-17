namespace OurSpace.SocialGraph.Application;

public enum AccountEligibilityOutcome
{
    Eligible,
    Ineligible,
    Missing,
    Unavailable,
}

public enum RemoteAccountLookupOutcome
{
    Found,
    Missing,
    Unavailable,
}

public sealed record RemoteAccountStatus(Guid AccountId, string Status, long Version, bool Eligible);

public sealed record RemoteAccountLookup(RemoteAccountLookupOutcome Outcome, RemoteAccountStatus? Account);

/// <summary>Authoritative Identity account checks used by the social-graph service.</summary>
public interface IIdentityAccountClient
{
    Task<AccountEligibilityOutcome> CheckAsync(Guid accountId, long accountVersion, CancellationToken cancellationToken);

    Task<RemoteAccountLookup> GetStatusAsync(Guid accountId, CancellationToken cancellationToken);
}

public sealed class GraphEligibilityUnavailableException()
    : Exception("Account eligibility could not be verified.");

public sealed class GraphTargetUnavailableException(string message) : Exception(message);
