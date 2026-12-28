extern alias ContentApi;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OurSpace.Content.Application;
using OurSpace.Content.Domain;
using OurSpace.Hosting;

namespace OurSpace.Backend.IntegrationTests;

internal sealed class TestContentIdentityClient : IIdentityAccountClient
{
    private readonly Dictionary<Guid, RemoteAccountStatus> accounts = [];

    public bool Unavailable { get; set; }

    public void AddActiveAccount(Guid accountId, long version = 1) =>
        accounts[accountId] = new RemoteAccountStatus(accountId, "Active", version, true);

    public void SetAccount(Guid accountId, string status, long version, bool eligible) =>
        accounts[accountId] = new RemoteAccountStatus(accountId, status, version, eligible);

    public Task<AccountEligibilityOutcome> CheckAsync(Guid accountId, long accountVersion, CancellationToken cancellationToken)
    {
        if (Unavailable) return Task.FromResult(AccountEligibilityOutcome.Unavailable);
        if (!accounts.TryGetValue(accountId, out var account)) return Task.FromResult(AccountEligibilityOutcome.Missing);
        return Task.FromResult(account.Eligible && account.Version == accountVersion
            ? AccountEligibilityOutcome.Eligible
            : AccountEligibilityOutcome.Ineligible);
    }

    public Task<RemoteAccountLookup> GetStatusAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (Unavailable) return Task.FromResult(new RemoteAccountLookup(AccountStatusOutcome.Unavailable, null));
        return Task.FromResult(accounts.TryGetValue(accountId, out var account)
            ? new RemoteAccountLookup(AccountStatusOutcome.Found, account)
            : new RemoteAccountLookup(AccountStatusOutcome.Missing, null));
    }
}

internal sealed class TestContentSocialGraphClient : ISocialGraphClient
{
    private readonly HashSet<(Guid Low, Guid High)> friendships = [];
    private readonly HashSet<(Guid Blocker, Guid Blocked)> blocks = [];

    public bool Unavailable { get; set; }
    public int Calls { get; private set; }

    public void AddFriendship(Guid userA, Guid userB) => friendships.Add(Pair(userA, userB));
    public void RemoveFriendship(Guid userA, Guid userB) => friendships.Remove(Pair(userA, userB));
    public void AddBlock(Guid blocker, Guid blocked) => blocks.Add((blocker, blocked));
    public void RemoveBlock(Guid blocker, Guid blocked) => blocks.Remove((blocker, blocked));

    public Task<IReadOnlyList<RelationshipAuthorization>> EvaluateAsync(
        Guid viewerId, IReadOnlyCollection<Guid> targetIds, CancellationToken cancellationToken)
    {
        Calls++;
        if (Unavailable)
            throw new ContentDependencyUnavailableException("Social Graph is unavailable in this test.");
        IReadOnlyList<RelationshipAuthorization> items = targetIds.Distinct().Select(targetId =>
        {
            if (targetId == viewerId) return new RelationshipAuthorization(targetId, false, false, false);
            var isFriend = friendships.Contains(Pair(viewerId, targetId));
            var blocked = blocks.Contains((viewerId, targetId)) || blocks.Contains((targetId, viewerId));
            return new RelationshipAuthorization(targetId, isFriend, blocked, isFriend && !blocked);
        }).ToList();
        return Task.FromResult(items);
    }

    private static (Guid Low, Guid High) Pair(Guid userA, Guid userB) =>
        userA.CompareTo(userB) <= 0 ? (userA, userB) : (userB, userA);
}

internal sealed class ContentApiFactory(string connection) : WebApplicationFactory<ContentApi::Program>
{
    internal TestContentIdentityClient Accounts { get; } = new();
    internal TestContentSocialGraphClient Graph { get; } = new();
    internal string Connection { get; } = connection;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Content"] = Connection,
                ["Authentication:Authority"] = "https://identity.example.test",
                ["Authentication:Audience"] = ServiceAuthentication.ContentScope,
                ["Eligibility:Authority"] = "https://identity.example.test",
                ["Eligibility:ClientId"] = ServiceAuthentication.ContentServiceClientId,
                ["Eligibility:ClientSecret"] = "test-only-content-service-secret-not-for-deployment",
                ["SocialGraph:Authority"] = "https://identity.example.test",
                ["SocialGraph:Origin"] = "https://social-graph.example.test",
                ["SocialGraph:ClientId"] = ServiceAuthentication.ContentServiceClientId,
                ["SocialGraph:ClientSecret"] = "test-only-content-service-secret-not-for-deployment",
                ["Broker:Host"] = "127.0.0.1",
                ["Broker:Port"] = "5672",
                ["Broker:VirtualHost"] = "/",
                ["Broker:Username"] = "test-only-broker-user",
                ["Broker:Password"] = "test-only-broker-password",
                ["Broker:Tls"] = "false",
                ["Broker:CaCertificatePath"] = "",
                ["Broker:Exchange"] = "ourspace.test.content",
                ["Outbox:PollIntervalMilliseconds"] = "600000",
                ["Outbox:BatchSize"] = "50",
                ["Outbox:ProcessedRetentionDays"] = "30",
                ["Outbox:PruneIntervalMinutes"] = "60",
                ["Media:RetentionHours"] = "24",
                ["Media:IntervalMinutes"] = "60",
            }));
        builder.ConfigureTestServices(services =>
        {
            services.AddScoped<IIdentityAccountClient>(_ => Accounts);
            services.AddSingleton<ISocialGraphClient>(Graph);
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultForbidScheme = TestAuthenticationHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, _ => { });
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
