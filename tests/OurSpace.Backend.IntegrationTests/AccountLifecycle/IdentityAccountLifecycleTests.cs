using Microsoft.EntityFrameworkCore;
using Npgsql;
using OurSpace.Identity.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class IdentityAccountLifecycleTests
{
    private static IdentityUserAccount Account(bool confirmed = true) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserName = "learner@example.test",
            Email = "learner@example.test",
            EmailConfirmed = confirmed,
            Status = AccountStatus.Active,
            AccountVersion = 1,
        };

    [Fact]
    public void NewAccountsStartActiveAtVersionOneAndAreEligible()
    {
        var account = Account();
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Equal(1, account.AccountVersion);
        Assert.True(AccountLifecycle.IsEligible(account, 1));
        Assert.False(AccountLifecycle.IsEligible(account, null));
        Assert.False(AccountLifecycle.IsEligible(account, 2));
        Assert.False(AccountLifecycle.IsEligible(Account(confirmed: false), 1));
    }

    [Fact]
    public void SuspensionAndReactivationIncrementVersionsAndInvalidateOldTokens()
    {
        var account = Account();
        var suspended = AccountLifecycle.Suspend(account, 1);
        Assert.True(suspended.Changed);
        Assert.Equal(AccountStatus.Suspended, account.Status);
        Assert.Equal(2, account.AccountVersion);
        Assert.False(AccountLifecycle.IsEligible(account, 1));

        // Repeating the same transition is idempotent, even with the previously observed version.
        Assert.False(AccountLifecycle.Suspend(account, 1).Changed);
        Assert.Equal(2, account.AccountVersion);

        Assert.Throws<AccountLifecycleConflictException>(() => AccountLifecycle.Reactivate(account, 1));
        var reactivated = AccountLifecycle.Reactivate(account, 2);
        Assert.True(reactivated.Changed);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Equal(3, account.AccountVersion);
        Assert.False(AccountLifecycle.IsEligible(account, 1));
        Assert.False(AccountLifecycle.IsEligible(account, 2));
        Assert.True(AccountLifecycle.IsEligible(account, 3));
    }

    [Fact]
    public void DeletionRequestIsTerminalAndIdempotent()
    {
        var account = Account();
        var requested = AccountLifecycle.RequestDeletion(account, 1);
        Assert.True(requested.Changed);
        Assert.Equal(AccountStatus.DeletionRequested, account.Status);
        Assert.Equal(2, account.AccountVersion);
        Assert.False(AccountLifecycle.IsEligible(account, 1));
        Assert.False(AccountLifecycle.IsEligible(account, 2));

        Assert.False(AccountLifecycle.RequestDeletion(account, 1).Changed);
        Assert.Equal(2, account.AccountVersion);
        Assert.Throws<AccountTransitionException>(() => AccountLifecycle.Reactivate(account, 2));
        Assert.Throws<AccountTransitionException>(() => AccountLifecycle.Suspend(account, 2));
    }

    [Fact]
    public void DeletionRequestFromSuspendedAccountIsAllowed()
    {
        var account = Account();
        AccountLifecycle.Suspend(account, 1);
        var requested = AccountLifecycle.RequestDeletion(account, 2);
        Assert.True(requested.Changed);
        Assert.Equal(AccountStatus.DeletionRequested, account.Status);
        Assert.Equal(3, account.AccountVersion);
    }

    [Fact]
    public void InvalidExpectedVersionIsRejected()
    {
        var account = Account();
        Assert.Throws<ArgumentOutOfRangeException>(() => AccountLifecycle.Suspend(account, 0));
        Assert.Throws<AccountLifecycleConflictException>(() => AccountLifecycle.Suspend(account, 2));
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Equal(1, account.AccountVersion);
    }

}

public sealed class IdentityAccountLifecycleDatabaseTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task IdentityDatabaseDefaultsNewAccountsAndEnforcesStatusConstraint()
    {
        await using var database = new IdentityStoreContext(new DbContextOptionsBuilder<IdentityStoreContext>()
            .UseNpgsql(postgres.IdentityConnection).UseOpenIddict().Options);
        var id = Guid.NewGuid();
        database.Users.Add(new IdentityUserAccount
        {
            Id = id,
            UserName = id + "@example.test",
            NormalizedUserName = (id + "@example.test").ToUpperInvariant(),
            Email = id + "@example.test",
            NormalizedEmail = (id + "@example.test").ToUpperInvariant(),
        });
        await database.SaveChangesAsync();
        database.ChangeTracker.Clear();
        var loaded = await database.Users.SingleAsync(user => user.Id == id);
        Assert.Equal(AccountStatus.Active, loaded.Status);
        Assert.Equal(1, loaded.AccountVersion);

        await Assert.ThrowsAsync<PostgresException>(() => database.Database.ExecuteSqlRawAsync(
            "UPDATE \"AspNetUsers\" SET \"Status\" = 'Unknown' WHERE \"Id\" = {0}", id));
    }
}
