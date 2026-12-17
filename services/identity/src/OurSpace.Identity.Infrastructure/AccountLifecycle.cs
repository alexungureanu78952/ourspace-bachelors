namespace OurSpace.Identity.Infrastructure;

/// <summary>Identity-owned account lifecycle states. The account row and version are authoritative.</summary>
public enum AccountStatus
{
    Active,
    Suspended,
    DeletionRequested,
}

public sealed class AccountLifecycleConflictException(string message) : Exception(message);

public sealed class AccountTransitionException(string message) : Exception(message);

public sealed record AccountTransition(AccountStatus Status, long Version, bool Changed);

/// <summary>
/// Versioned, idempotent account state transitions. Callers must pass the version they observed; a stale
/// operator action is rejected unless the requested state is already applied.
/// </summary>
public static class AccountLifecycle
{
    public static AccountTransition Suspend(IdentityUserAccount account, long expectedVersion) =>
        Transition(account, expectedVersion, AccountStatus.Suspended);

    public static AccountTransition Reactivate(IdentityUserAccount account, long expectedVersion) =>
        Transition(account, expectedVersion, AccountStatus.Active);

    public static AccountTransition RequestDeletion(IdentityUserAccount account, long expectedVersion) =>
        Transition(account, expectedVersion, AccountStatus.DeletionRequested);

    public static AccountTransition Transition(
        IdentityUserAccount account,
        long expectedVersion,
        AccountStatus target)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (expectedVersion < 1)
            throw new ArgumentOutOfRangeException(nameof(expectedVersion), "Expected version must be positive.");
        if (account.Status == target)
            return new AccountTransition(account.Status, account.AccountVersion, false);
        if (account.Status == AccountStatus.DeletionRequested)
            throw new AccountTransitionException(
                "A deletion-requested account is terminal and cannot transition to another state.");
        if (account.AccountVersion != expectedVersion)
            throw new AccountLifecycleConflictException(
                $"Expected account version {expectedVersion}, but the current version is {account.AccountVersion}.");
        if (target is not (AccountStatus.Active or AccountStatus.Suspended or AccountStatus.DeletionRequested))
            throw new AccountTransitionException("Unknown account status.");

        account.Status = target;
        account.AccountVersion++;
        return new AccountTransition(account.Status, account.AccountVersion, true);
    }

    public static bool IsActive(AccountStatus status, bool emailConfirmed) =>
        emailConfirmed && status == AccountStatus.Active;

    /// <summary>
    /// Authoritative eligibility rule: the account must have a confirmed email, be Active and match the
    /// caller's captured account version.
    /// </summary>
    public static bool IsEligible(AccountStatus status, bool emailConfirmed, long version, long capturedVersion) =>
        IsActive(status, emailConfirmed) && version == capturedVersion;

    /// <summary>
    /// Authoritative eligibility rule shared by Identity endpoints and service callers: the account must exist,
    /// have a confirmed email, be Active and match the caller's captured account version.
    /// </summary>
    public static bool IsEligible(IdentityUserAccount? account, long? capturedVersion) =>
        account is not null &&
        capturedVersion is { } version &&
        IsEligible(account.Status, account.EmailConfirmed, account.AccountVersion, version);
}
