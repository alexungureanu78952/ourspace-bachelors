extern alias GraphApi;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OurSpace.SocialGraph.Application;

namespace OurSpace.Backend.IntegrationTests;

internal sealed class TestIdentityAccountClient : IIdentityAccountClient
{
    private readonly HashSet<Guid> eligibleCallers = [];
    private readonly HashSet<Guid> ineligibleCallers = [];
    private readonly Dictionary<Guid, RemoteAccountStatus> accounts = [];

    public bool Unavailable { get; set; }

    public void AddActiveAccount(Guid accountId, long version = 1)
    {
        eligibleCallers.Add(accountId);
        accounts[accountId] = new RemoteAccountStatus(accountId, "Active", version, true);
    }

    public void SetAccount(Guid accountId, string status, long version, bool eligible) =>
        accounts[accountId] = new RemoteAccountStatus(accountId, status, version, eligible);

    public void SetCaller(Guid accountId, bool eligible)
    {
        if (eligible)
        {
            ineligibleCallers.Remove(accountId);
            eligibleCallers.Add(accountId);
        }
        else
        {
            eligibleCallers.Remove(accountId);
            ineligibleCallers.Add(accountId);
        }
    }

    public Task<AccountEligibilityOutcome> CheckAsync(
        Guid accountId, long accountVersion, CancellationToken cancellationToken)
    {
        if (Unavailable) return Task.FromResult(AccountEligibilityOutcome.Unavailable);
        if (eligibleCallers.Contains(accountId)) return Task.FromResult(AccountEligibilityOutcome.Eligible);
        if (ineligibleCallers.Contains(accountId)) return Task.FromResult(AccountEligibilityOutcome.Ineligible);
        return Task.FromResult(AccountEligibilityOutcome.Missing);
    }

    public Task<RemoteAccountLookup> GetStatusAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (Unavailable) return Task.FromResult(new RemoteAccountLookup(RemoteAccountLookupOutcome.Unavailable, null));
        return Task.FromResult(accounts.TryGetValue(accountId, out var account)
            ? new RemoteAccountLookup(RemoteAccountLookupOutcome.Found, account)
            : new RemoteAccountLookup(RemoteAccountLookupOutcome.Missing, null));
    }
}

internal sealed class SocialGraphApiFactory(
    string connection, bool fakeAuthentication = true, bool fakeEligibility = true) : WebApplicationFactory<GraphApi::Program>
{
    internal TestIdentityAccountClient Accounts { get; } = new();
    internal string Connection { get; } = connection;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:SocialGraph"] = Connection,
                ["Authentication:Authority"] = "https://identity.example.test",
                ["Authentication:Audience"] = "ourspace.social-graph",
                ["Eligibility:Authority"] = "https://identity.example.test",
                ["Eligibility:ClientId"] = "ourspace-social-graph-service",
                ["Eligibility:ClientSecret"] = "test-only-social-graph-service-secret-not-for-deployment",
                ["Broker:Host"] = "127.0.0.1",
                ["Broker:Port"] = "5672",
                ["Broker:VirtualHost"] = "/",
                ["Broker:Username"] = "test-only-broker-user",
                ["Broker:Password"] = "test-only-broker-password",
                ["Broker:Tls"] = "false",
                ["Broker:CaCertificatePath"] = "",
                ["Broker:Exchange"] = "ourspace.test.social-graph",
                ["Outbox:PollIntervalMilliseconds"] = "600000",
                ["Outbox:BatchSize"] = "50",
            }));
        builder.ConfigureTestServices(services =>
        {
            if (fakeEligibility)
                services.AddScoped<IIdentityAccountClient>(_ => Accounts);
            if (fakeAuthentication)
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName;
                    options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
                    options.DefaultForbidScheme = TestAuthenticationHandler.SchemeName;
                }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, _ => { });
            }
        });
    }

    internal HttpClient ClientFor(Guid accountId, long accountVersion = 1)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", accountId.ToString("D"));
        client.DefaultRequestHeaders.Add("X-Test-Account-Version", accountVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return client;
    }

    internal HttpClient ServiceClientFor(string clientId, string scope)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Client", clientId);
        client.DefaultRequestHeaders.Add("X-Test-Scope", scope);
        return client;
    }
}

internal sealed class FixedCurrentUser(Guid? userId, long? accountVersion) : ICurrentUser
{
    public Guid? UserId => userId;
    public long? AccountVersion => accountVersion;
}

internal static class Pg
{
    /// <summary>Caps each per-test connection pool so parallel test classes stay under PostgreSQL max_connections.</summary>
    public static string Test(string connection)
    {
        var builder = new NpgsqlConnectionStringBuilder(connection) { MaxPoolSize = 5, MinPoolSize = 0 };
        return builder.ConnectionString;
    }
}
