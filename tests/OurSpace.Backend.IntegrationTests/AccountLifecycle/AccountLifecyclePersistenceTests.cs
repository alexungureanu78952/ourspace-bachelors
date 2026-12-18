extern alias IdentityApi;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using OurSpace.Bff.Infrastructure;
using OurSpace.Hosting;
using OurSpace.Identity.Infrastructure;
using OurSpace.Profiles.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class AccountLifecyclePersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task IdentityTransitionAtomicallyWritesOutboxAndRevokesGrants()
    {
        var accountId = Guid.NewGuid();
        await using (var database = IdentityContext())
        {
            database.Users.Add(Account(accountId));
            database.Set<OpenIddictEntityFrameworkCoreAuthorization>().Add(new OpenIddictEntityFrameworkCoreAuthorization
            {
                Id = Guid.NewGuid().ToString(),
                Subject = accountId.ToString(),
                Status = OpenIddictConstants.Statuses.Valid,
                Type = OpenIddictConstants.AuthorizationTypes.Permanent,
                Scopes = "[\"openid\"]",
                CreationDate = DateTime.UtcNow,
            });
            await database.SaveChangesAsync();
        }

        string eventIdText;
        await using (var database = IdentityContext())
        {
            var service = new AccountLifecycleService(database, TimeProvider.System);
            var transition = await service.TransitionAsync(
                accountId, 1, AccountStatus.Suspended, "correlation-1", "causation-1", CancellationToken.None);
            Assert.True(transition.Changed);
            Assert.Equal(AccountStatus.Suspended, transition.Status);
            Assert.Equal(2, transition.Version);
        }

        await using (var database = IdentityContext())
        {
            var account = await database.Users.AsNoTracking().SingleAsync(user => user.Id == accountId);
            Assert.Equal(AccountStatus.Suspended, account.Status);
            Assert.Equal(2, account.AccountVersion);
            var authorization = await database.Set<OpenIddictEntityFrameworkCoreAuthorization>()
                .AsNoTracking().SingleAsync(item => item.Subject == accountId.ToString());
            Assert.Equal(OpenIddictConstants.Statuses.Revoked, authorization.Status);
            var outbox = await database.OutboxMessages.AsNoTracking().SingleAsync(item => item.AccountId == accountId);
            eventIdText = outbox.EventId.ToString("D");
            Assert.Equal(AccountLifecycleProtocol.EventType, outbox.EventType);
            Assert.Equal(AccountLifecycleProtocol.SchemaVersion, outbox.SchemaVersion);
            Assert.Equal(AccountLifecycleProtocol.Producer, outbox.Producer);
            Assert.Equal(2, outbox.AccountVersion);
            Assert.Equal("correlation-1", outbox.CorrelationId);
            Assert.Equal("causation-1", outbox.CausationId);
            Assert.Null(outbox.ProcessedAt);
            Assert.Equal(0, outbox.AttemptCount);
            using var payload = JsonDocument.Parse(outbox.Payload);
            Assert.Equal("Suspended", payload.RootElement.GetProperty("status").GetString());

            var service = new AccountLifecycleService(database, TimeProvider.System);
            var repeated = await service.TransitionAsync(
                accountId, 1, AccountStatus.Suspended, "correlation-1", null, CancellationToken.None);
            Assert.False(repeated.Changed);
            Assert.Equal(2, repeated.Version);
            Assert.Single(await database.OutboxMessages.Where(item => item.AccountId == accountId).ToListAsync());

            await Assert.ThrowsAsync<AccountLifecycleConflictException>(() => service.TransitionAsync(
                accountId, 1, AccountStatus.Active, "correlation-1", null, CancellationToken.None));
            var reactivated = await service.TransitionAsync(
                accountId, 2, AccountStatus.Active, "correlation-2", null, CancellationToken.None);
            Assert.True(reactivated.Changed);
            Assert.Equal(3, reactivated.Version);
            var deleting = await service.TransitionAsync(
                accountId, 3, AccountStatus.DeletionRequested, "correlation-3", null, CancellationToken.None);
            Assert.True(deleting.Changed);
            Assert.Equal(4, deleting.Version);
            Assert.Equal(3, await database.OutboxMessages.CountAsync(item => item.AccountId == accountId));
        }

        Assert.NotEqual(Guid.Empty, Guid.Parse(eventIdText));
        await using var cleanup = IdentityContext();
        var rows = await cleanup.OutboxMessages.Where(item => item.AccountId == accountId).ToListAsync();
        cleanup.OutboxMessages.RemoveRange(rows);
        await cleanup.SaveChangesAsync();
    }

    [Fact]
    public async Task IdentityTransitionRollsBackAccountAndGrantWhenOutboxInsertFails()
    {
        var accountId = Guid.NewGuid();
        var trigger = "test_fail_outbox_" + accountId.ToString("N");
        await using (var database = IdentityContext())
        {
            database.Users.Add(Account(accountId));
            database.Set<OpenIddictEntityFrameworkCoreAuthorization>().Add(new OpenIddictEntityFrameworkCoreAuthorization
            {
                Id = Guid.NewGuid().ToString(),
                Subject = accountId.ToString(),
                Status = OpenIddictConstants.Statuses.Valid,
                Type = OpenIddictConstants.AuthorizationTypes.Permanent,
                Scopes = "[\"openid\"]",
                CreationDate = DateTime.UtcNow,
            });
            await database.SaveChangesAsync();
            var createTrigger = "CREATE FUNCTION \"" + trigger + "\"() RETURNS trigger AS $$" +
                " BEGIN IF NEW.\"AccountId\" = '" + accountId + "' THEN RAISE EXCEPTION 'forced outbox failure'; END IF; RETURN NEW; END $$ LANGUAGE plpgsql;" +
                " CREATE TRIGGER \"" + trigger + "\" BEFORE INSERT ON \"IdentityOutboxMessages\" FOR EACH ROW EXECUTE FUNCTION \"" + trigger + "\"();";
            await database.Database.ExecuteSqlRawAsync(createTrigger);
        }

        try
        {
            await using (var database = IdentityContext())
            {
                var service = new AccountLifecycleService(database, TimeProvider.System);
                await Assert.ThrowsAsync<DbUpdateException>(() => service.TransitionAsync(
                    accountId, 1, AccountStatus.Suspended, "rollback", null, CancellationToken.None));
            }

            await using var verification = IdentityContext();
            var account = await verification.Users.AsNoTracking().SingleAsync(user => user.Id == accountId);
            Assert.Equal(AccountStatus.Active, account.Status);
            Assert.Equal(1, account.AccountVersion);
            var authorization = await verification.Set<OpenIddictEntityFrameworkCoreAuthorization>()
                .AsNoTracking().SingleAsync(item => item.Subject == accountId.ToString());
            Assert.Equal(OpenIddictConstants.Statuses.Valid, authorization.Status);
            Assert.Equal(0, await verification.OutboxMessages.CountAsync(item => item.AccountId == accountId));
        }
        finally
        {
            await using var cleanup = IdentityContext();
            var dropTrigger = "DROP TRIGGER IF EXISTS \"" + trigger + "\" ON \"IdentityOutboxMessages\"; DROP FUNCTION IF EXISTS \"" + trigger + "\"();";
            await cleanup.Database.ExecuteSqlRawAsync(dropTrigger);
        }
    }

    [Fact]
    public async Task OperatorCommandsTransitionWithExpectedVersionAndReportConflicts()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using (var setup = new IdentityStoreContext(new DbContextOptionsBuilder<IdentityStoreContext>()
            .UseNpgsql(connection).Options))
        {
            await setup.Database.MigrateAsync();
        }

        var accountId = Guid.NewGuid();
        var services = new ServiceCollection();
        services.AddDbContext<IdentityStoreContext>(options => options.UseNpgsql(connection));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AccountLifecycleService>();
        await using var provider = services.BuildServiceProvider();
        string? originalStamp;
        using (var scope = provider.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<IdentityStoreContext>();
            var account = Account(accountId);
            database.Users.Add(account);
            await database.SaveChangesAsync();
            originalStamp = account.SecurityStamp;
        }

        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.Equal(2, await IdentityApi::OurSpace.Identity.Api.AccountOperatorCommand.TryRunAsync(
            ["--suspend-account", accountId.ToString(), "--expected-version", "1", "--unknown", "x"],
            provider, output, error, CancellationToken.None));
        Assert.Contains("Unknown or unexpected operator argument", error.ToString());

        output.GetStringBuilder().Clear();
        error.GetStringBuilder().Clear();
        Assert.Equal(0, await IdentityApi::OurSpace.Identity.Api.AccountOperatorCommand.TryRunAsync(
            ["--suspend-account", accountId.ToString(), "--expected-version", "1", "--correlation-id", "operator-test"],
            provider, output, error, CancellationToken.None));
        Assert.Contains("status=Suspended version=2 changed=true", output.ToString());
        await using (var database = IdentityContext(connection))
        {
            var account = await database.Users.AsNoTracking().SingleAsync(user => user.Id == accountId);
            Assert.Equal(AccountStatus.Suspended, account.Status);
            Assert.Equal(2, account.AccountVersion);
            Assert.NotEqual(originalStamp, account.SecurityStamp);
            Assert.Single(await database.OutboxMessages.Where(item => item.AccountId == accountId).ToListAsync());
        }

        output.GetStringBuilder().Clear();
        error.GetStringBuilder().Clear();
        Assert.Equal(0, await IdentityApi::OurSpace.Identity.Api.AccountOperatorCommand.TryRunAsync(
            ["--suspend-account", accountId.ToString(), "--expected-version", "1"], provider, output, error, CancellationToken.None));
        Assert.Contains("changed=false", output.ToString());
        Assert.Equal(1, (await CountOutboxAsync(connection, accountId)));

        output.GetStringBuilder().Clear();
        error.GetStringBuilder().Clear();
        Assert.Equal(1, await IdentityApi::OurSpace.Identity.Api.AccountOperatorCommand.TryRunAsync(
            ["--reactivate-account", accountId.ToString(), "--expected-version", "1"], provider, output, error, CancellationToken.None));
        Assert.Contains("Expected account version 1", error.ToString());
        Assert.Equal(2, (await ReadAccountAsync(connection, accountId)).AccountVersion);

        output.GetStringBuilder().Clear();
        error.GetStringBuilder().Clear();
        Assert.Equal(0, await IdentityApi::OurSpace.Identity.Api.AccountOperatorCommand.TryRunAsync(
            ["--reactivate-account", accountId.ToString(), "--expected-version", "2"], provider, output, error, CancellationToken.None));
        Assert.Contains("status=Active version=3 changed=true", output.ToString());

        Assert.Equal(1, await IdentityApi::OurSpace.Identity.Api.AccountOperatorCommand.TryRunAsync(
            ["--reactivate-account", Guid.NewGuid().ToString(), "--expected-version", "1"], provider, output, error, CancellationToken.None));

        using (var scope = provider.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<IdentityStoreContext>();
            var lifecycle = scope.ServiceProvider.GetRequiredService<AccountLifecycleService>();
            await lifecycle.TransitionAsync(accountId, 3, AccountStatus.DeletionRequested, "operator-test", null, CancellationToken.None);
            var terminalError = new StringWriter();
            Assert.Equal(1, await IdentityApi::OurSpace.Identity.Api.AccountOperatorCommand.TryRunAsync(
                ["--reactivate-account", accountId.ToString(), "--expected-version", "4"],
                scope.ServiceProvider, new StringWriter(), terminalError, CancellationToken.None));
            Assert.Contains("terminal", terminalError.ToString());
            Assert.Equal(3, await CountOutboxAsync(connection, accountId));
        }
    }

    private static IdentityStoreContext IdentityContext(string connection) =>
        new(new DbContextOptionsBuilder<IdentityStoreContext>().UseNpgsql(connection).Options);

    private static async Task<IdentityUserAccount> ReadAccountAsync(string connection, Guid accountId)
    {
        await using var database = IdentityContext(connection);
        return await database.Users.AsNoTracking().SingleAsync(user => user.Id == accountId);
    }

    private static async Task<int> CountOutboxAsync(string connection, Guid accountId)
    {
        await using var database = IdentityContext(connection);
        return await database.OutboxMessages.CountAsync(item => item.AccountId == accountId);
    }

    [Fact]
    public async Task OutboxDispatcherRetriesPendingRowsReplaysAndHandlesPublisherUncertainty()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using (var setup = new IdentityStoreContext(new DbContextOptionsBuilder<IdentityStoreContext>()
            .UseNpgsql(connection).Options))
        {
            await setup.Database.MigrateAsync();
        }

        var services = new ServiceCollection();
        services.AddDbContext<IdentityStoreContext>(options => options.UseNpgsql(connection));
        await using var provider = services.BuildServiceProvider();
        var accountA = Guid.NewGuid();
        var accountB = Guid.NewGuid();
        using (var scope = provider.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<IdentityStoreContext>();
            database.Users.Add(Account(accountA));
            database.Users.Add(Account(accountB));
            await database.SaveChangesAsync();
            var lifecycle = new AccountLifecycleService(database, TimeProvider.System);
            await lifecycle.TransitionAsync(accountA, 1, AccountStatus.Suspended, "dispatch-a", null, CancellationToken.None);
            await lifecycle.TransitionAsync(accountB, 1, AccountStatus.Suspended, "dispatch-b", null, CancellationToken.None);
        }

        var publisher = new TestAccountLifecyclePublisher();
        var dispatcher = new IdentityApi::OurSpace.Identity.Api.AccountOutboxDispatcher(
            provider.GetRequiredService<IServiceScopeFactory>(), publisher, TimeProvider.System,
            Options.Create(new IdentityApi::OurSpace.Identity.Api.OutboxDispatchSettings { BatchSize = 10 }),
            NullLogger<IdentityApi::OurSpace.Identity.Api.AccountOutboxDispatcher>.Instance);

        publisher.Failure = new InvalidOperationException("broker offline");
        Assert.Equal(0, await dispatcher.DispatchPendingAsync(CancellationToken.None));
        using (var scope = provider.CreateScope())
        {
            var row = await scope.ServiceProvider.GetRequiredService<IdentityStoreContext>()
                .OutboxMessages.AsNoTracking().SingleAsync(item => item.AccountId == accountA);
            Assert.Null(row.ProcessedAt);
            Assert.Equal(1, row.AttemptCount);
            Assert.Contains("broker offline", row.LastError);
        }

        publisher.Failure = null;
        Assert.Equal(2, await dispatcher.DispatchPendingAsync(CancellationToken.None));
        Assert.Equal(2, publisher.Events.Count);
        using (var scope = provider.CreateScope())
        {
            var rows = await scope.ServiceProvider.GetRequiredService<IdentityStoreContext>()
                .OutboxMessages.AsNoTracking().OrderBy(item => item.CorrelationId).ToListAsync();
            Assert.All(rows, row =>
            {
                Assert.NotNull(row.ProcessedAt);
                Assert.InRange(row.AttemptCount, 1, 2);
                Assert.Null(row.LastError);
            });
            Assert.Contains(rows, row => row.AttemptCount == 2);
        }

        Assert.Equal(2, await dispatcher.ReplayAllAsync(CancellationToken.None));
        Assert.Equal(4, publisher.Events.Count);

        var accountC = Guid.NewGuid();
        using (var scope = provider.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<IdentityStoreContext>();
            database.Users.Add(Account(accountC));
            await database.SaveChangesAsync();
            var lifecycle = new AccountLifecycleService(database, TimeProvider.System);
            await lifecycle.TransitionAsync(accountC, 1, AccountStatus.Suspended, "uncertain", null, CancellationToken.None);
        }

        publisher.Failure = new InvalidOperationException("uncertain acknowledgement");
        publisher.ThrowAfterPublish = true;
        Assert.Equal(0, await dispatcher.DispatchPendingAsync(CancellationToken.None));
        publisher.Failure = null;
        publisher.ThrowAfterPublish = false;
        Assert.Equal(1, await dispatcher.DispatchPendingAsync(CancellationToken.None));
        var publishedForC = publisher.Events.Where(item => item.AccountId == accountC).ToList();
        Assert.Equal(2, publishedForC.Count);
        Assert.Equal(publishedForC[0].EventId, publishedForC[1].EventId);
        using (var scope = provider.CreateScope())
        {
            var row = await scope.ServiceProvider.GetRequiredService<IdentityStoreContext>()
                .OutboxMessages.AsNoTracking().SingleAsync(item => item.AccountId == accountC);
            Assert.NotNull(row.ProcessedAt);
            Assert.Equal(2, row.AttemptCount);
            Assert.Null(row.LastError);
        }
    }

    [Fact]
    public async Task ProfilesHandlerDeduplicatesOrdersAndRollsBackProjectionAtomically()
    {
        var accountId = Guid.NewGuid();
        var suspendedEvent = EventId();
        var suspended = Event(accountId, 2, "Suspended", suspendedEvent);
        await using (var database = ProfilesContext())
            Assert.Equal(AccountLifecycleHandleResult.Ack,
                await new ProfilesAccountLifecycleHandler(database, TimeProvider.System).HandleAsync(suspended, CancellationToken.None));
        await using (var database = ProfilesContext())
            Assert.Equal(AccountLifecycleHandleResult.Ack,
                await new ProfilesAccountLifecycleHandler(database, TimeProvider.System).HandleAsync(suspended, CancellationToken.None));
        await using (var database = ProfilesContext())
        {
            Assert.Equal(1, await database.AccountLifecycleInboxMessages.CountAsync(item => item.AccountId == accountId));
            var projection = await database.AccountStatusProjections.AsNoTracking().SingleAsync(item => item.AccountId == accountId);
            Assert.Equal("Suspended", projection.Status);
            Assert.Equal(2, projection.Version);
        }

        var active = Event(accountId, 3, "Active", EventId());
        await using (var database = ProfilesContext())
            await new ProfilesAccountLifecycleHandler(database, TimeProvider.System).HandleAsync(active, CancellationToken.None);
        var delayedSuspension = Event(accountId, 2, "Suspended", EventId());
        await using (var database = ProfilesContext())
            await new ProfilesAccountLifecycleHandler(database, TimeProvider.System).HandleAsync(delayedSuspension, CancellationToken.None);
        await using (var database = ProfilesContext())
        {
            var projection = await database.AccountStatusProjections.AsNoTracking().SingleAsync(item => item.AccountId == accountId);
            Assert.Equal("Active", projection.Status);
            Assert.Equal(3, projection.Version);
            Assert.Equal(3, await database.AccountLifecycleInboxMessages.CountAsync(item => item.AccountId == accountId));
        }

        var rollbackAccount = Guid.NewGuid();
        var trigger = "test_fail_projection_" + rollbackAccount.ToString("N");
        var dropTrigger = "DROP TRIGGER IF EXISTS \"" + trigger + "\" ON \"AccountStatusProjections\"; DROP FUNCTION IF EXISTS \"" + trigger + "\"();";
        await using (var database = ProfilesContext())
        {
            var createTrigger = "CREATE FUNCTION \"" + trigger + "\"() RETURNS trigger AS $$" +
                " BEGIN IF NEW.\"AccountId\" = '" + rollbackAccount + "' THEN RAISE EXCEPTION 'forced projection failure'; END IF; RETURN NEW; END $$ LANGUAGE plpgsql;" +
                " CREATE TRIGGER \"" + trigger + "\" BEFORE INSERT OR UPDATE ON \"AccountStatusProjections\" FOR EACH ROW EXECUTE FUNCTION \"" + trigger + "\"();";
            await database.Database.ExecuteSqlRawAsync(createTrigger);
        }

        try
        {
            var rollbackEvent = Event(rollbackAccount, 2, "Suspended", EventId());
            await using (var database = ProfilesContext())
            {
                var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
                    new ProfilesAccountLifecycleHandler(database, TimeProvider.System).HandleAsync(rollbackEvent, CancellationToken.None));
                Assert.Contains("forced projection failure", exception.InnerException?.InnerException?.Message ??
                    exception.InnerException?.Message ?? exception.Message);
            }

            await using (var database = ProfilesContext())
            {
                Assert.Equal(0, await database.AccountLifecycleInboxMessages.CountAsync(item => item.AccountId == rollbackAccount));
                Assert.False(await database.AccountStatusProjections.AnyAsync(item => item.AccountId == rollbackAccount));
                await database.Database.ExecuteSqlRawAsync(dropTrigger);
            }

            await using (var database = ProfilesContext())
                Assert.Equal(AccountLifecycleHandleResult.Ack,
                    await new ProfilesAccountLifecycleHandler(database, TimeProvider.System).HandleAsync(rollbackEvent, CancellationToken.None));
            await using (var database = ProfilesContext())
                Assert.Equal("Suspended", (await database.AccountStatusProjections.AsNoTracking()
                    .SingleAsync(item => item.AccountId == rollbackAccount)).Status);
        }
        finally
        {
            await using var cleanup = ProfilesContext();
            await cleanup.Database.ExecuteSqlRawAsync(dropTrigger);
        }
    }

    [Fact]
    public async Task BffHandlerDeduplicatesVersionsAndOnlyRemovesOlderSessions()
    {
        var accountId = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<SessionDbContext>().UseNpgsql(postgres.BffConnection).Options;
        var factory = new TestSessionDbContextFactory(options);
        await using (var database = await factory.CreateDbContextAsync())
        {
            for (var version = 1L; version <= 3; version++)
            {
                database.Sessions.Add(new SessionRecord
                {
                    Id = "lifecycle-" + Guid.NewGuid().ToString("N"),
                    Payload = [1],
                    ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                    AccountId = accountId,
                    AccountVersion = version,
                });
            }

            await database.SaveChangesAsync();
        }

        var handler = new BffAccountLifecycleHandler(factory, TimeProvider.System);
        var active = Event(accountId, 3, "Active", EventId());
        Assert.Equal(AccountLifecycleHandleResult.Ack, await handler.HandleAsync(active, CancellationToken.None));
        await using (var database = await factory.CreateDbContextAsync())
        {
            var sessions = await database.Sessions.AsNoTracking().Where(item => item.AccountId == accountId).ToListAsync();
            Assert.Single(sessions);
            Assert.Equal(3, sessions[0].AccountVersion);
            Assert.Equal(3, (await database.AccountStatusProjections.AsNoTracking()
                .SingleAsync(item => item.AccountId == accountId)).Version);
        }

        var delayedSuspension = Event(accountId, 2, "Suspended", EventId());
        Assert.Equal(AccountLifecycleHandleResult.Ack, await handler.HandleAsync(delayedSuspension, CancellationToken.None));
        await using (var database = await factory.CreateDbContextAsync())
        {
            var projection = await database.AccountStatusProjections.AsNoTracking().SingleAsync(item => item.AccountId == accountId);
            Assert.Equal("Active", projection.Status);
            Assert.Equal(3, projection.Version);
            Assert.True(await database.Sessions.AnyAsync(item => item.AccountId == accountId && item.AccountVersion == 3));
            Assert.Equal(2, await database.AccountLifecycleInboxMessages.CountAsync(item => item.AccountId == accountId));
        }

        var deletion = Event(accountId, 4, "DeletionRequested", EventId());
        Assert.Equal(AccountLifecycleHandleResult.Ack, await handler.HandleAsync(deletion, CancellationToken.None));
        Assert.Equal(AccountLifecycleHandleResult.Ack, await handler.HandleAsync(deletion, CancellationToken.None));
        await using (var database = await factory.CreateDbContextAsync())
        {
            var projection = await database.AccountStatusProjections.AsNoTracking().SingleAsync(item => item.AccountId == accountId);
            Assert.Equal("DeletionRequested", projection.Status);
            Assert.Equal(4, projection.Version);
            Assert.False(await database.Sessions.AnyAsync(item => item.AccountId == accountId));
            Assert.Equal(3, await database.AccountLifecycleInboxMessages.CountAsync(item => item.AccountId == accountId));
        }
    }

    private static Guid EventId() => Guid.NewGuid();

    private static AccountLifecycleEvent Event(Guid accountId, long version, string status, Guid eventId) =>
        new(eventId, AccountLifecycleProtocol.EventType, AccountLifecycleProtocol.SchemaVersion,
            AccountLifecycleProtocol.Producer, accountId, version, DateTimeOffset.UtcNow, "test-correlation", null, status);

    private static IdentityUserAccount Account(Guid id)
    {
        var email = "outbox-" + id.ToString("N") + "@example.test";
        return new IdentityUserAccount
        {
            Id = id,
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            Status = AccountStatus.Active,
            AccountVersion = 1,
        };
    }

    private IdentityStoreContext IdentityContext() =>
        new(new DbContextOptionsBuilder<IdentityStoreContext>().UseNpgsql(postgres.IdentityConnection).Options);

    private ProfilesDbContext ProfilesContext() =>
        new(new DbContextOptionsBuilder<ProfilesDbContext>().UseNpgsql(postgres.ProfilesConnection).Options);

    private sealed class TestSessionDbContextFactory(DbContextOptions<SessionDbContext> options)
        : IDbContextFactory<SessionDbContext>
    {
        public SessionDbContext CreateDbContext() => new(options);

        public Task<SessionDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new SessionDbContext(options));
    }
}
