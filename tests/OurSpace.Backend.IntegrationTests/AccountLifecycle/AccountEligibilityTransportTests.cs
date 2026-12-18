extern alias BffApi;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using OurSpace.Hosting;
using OurSpace.Profiles.Api.Security;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class AccountEligibilityTransportTests
{
    private static readonly Guid AccountId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task ServiceTokenIsCachedUntilShortlyBeforeExpiryButEligibilityIsNeverCached()
    {
        var clock = new ManualClock();
        var handler = new ScriptedHandler();
        await using var provider = BuildProvider(handler, clock);
        var transport = provider.GetRequiredService<IAccountEligibilityTransport>();

        var first = await transport.GetAsync(AccountId, 1, CancellationToken.None);
        var second = await transport.GetAsync(AccountId, 1, CancellationToken.None);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.True(first!.Eligible);
        Assert.Equal("Active", first.Status);
        Assert.Equal(1, first.Version);
        Assert.Equal(1, handler.TokenRequests);
        Assert.Equal(2, handler.EligibilityRequests);
        Assert.Contains("grant_type=client_credentials", handler.LastTokenBody, StringComparison.Ordinal);
        Assert.Contains("client_id=ourspace-profiles-service", handler.LastTokenBody, StringComparison.Ordinal);
        Assert.Contains("client_secret=" + TestSecret, handler.LastTokenBody, StringComparison.Ordinal);
        Assert.Contains("scope=ourspace.account-eligibility", handler.LastTokenBody, StringComparison.Ordinal);
        Assert.Equal("Bearer service-token-1", handler.LastAuthorization);

        clock.Now = clock.Now.AddSeconds(269);
        await transport.GetAsync(AccountId, 1, CancellationToken.None);
        Assert.Equal(1, handler.TokenRequests);
        Assert.Equal(3, handler.EligibilityRequests);

        clock.Now = clock.Now.AddSeconds(2);
        await transport.GetAsync(AccountId, 1, CancellationToken.None);
        Assert.Equal(2, handler.TokenRequests);
        Assert.Equal(4, handler.EligibilityRequests);
    }

    [Fact]
    public async Task TransportDistinguishesMissingAccountsFromUnavailableAuthority()
    {
        var clock = new ManualClock();
        var missingHandler = new ScriptedHandler { EligibilityStatus = HttpStatusCode.NotFound };
        await using (var provider = BuildProvider(missingHandler, clock))
            Assert.Null(await provider.GetRequiredService<IAccountEligibilityTransport>().GetAsync(AccountId, 1, CancellationToken.None));

        var unavailableHandler = new ScriptedHandler { EligibilityStatus = HttpStatusCode.ServiceUnavailable };
        await using (var provider = BuildProvider(unavailableHandler, clock))
        {
            var transport = provider.GetRequiredService<IAccountEligibilityTransport>();
            await Assert.ThrowsAsync<AccountEligibilityUnavailableException>(() => transport.GetAsync(AccountId, 1, CancellationToken.None));
        }

        var malformedHandler = new ScriptedHandler { MalformedEligibility = true };
        await using (var provider = BuildProvider(malformedHandler, clock))
        {
            var transport = provider.GetRequiredService<IAccountEligibilityTransport>();
            await Assert.ThrowsAsync<AccountEligibilityUnavailableException>(() => transport.GetAsync(AccountId, 1, CancellationToken.None));
        }

        var wrongAccountHandler = new ScriptedHandler { MismatchAccountId = true };
        await using (var provider = BuildProvider(wrongAccountHandler, clock))
        {
            var transport = provider.GetRequiredService<IAccountEligibilityTransport>();
            await Assert.ThrowsAsync<AccountEligibilityUnavailableException>(() => transport.GetAsync(AccountId, 1, CancellationToken.None));
        }

        var tokenFailureHandler = new ScriptedHandler { TokenStatus = HttpStatusCode.ServiceUnavailable };
        await using (var provider = BuildProvider(tokenFailureHandler, clock))
        {
            var transport = provider.GetRequiredService<IAccountEligibilityTransport>();
            await Assert.ThrowsAsync<AccountEligibilityUnavailableException>(() => transport.GetAsync(AccountId, 1, CancellationToken.None));
            Assert.Equal(1, tokenFailureHandler.TokenRequests);
            Assert.Equal(0, tokenFailureHandler.EligibilityRequests);
        }
    }

    [Fact]
    public async Task ProfilesAndBffAdaptersMapEligibilityOutcomes()
    {
        var transport = new StubTransport
        {
            Snapshot = new AccountEligibilitySnapshot(AccountId, "Active", 1, true),
        };
        var profiles = new IdentityAccountEligibilityService(transport);
        var bff = new BffApi::OurSpace.Bff.Api.IdentityAccountEligibilityService(transport);
        Assert.Equal(OurSpace.Profiles.Application.AccountEligibilityOutcome.Eligible,
            await profiles.CheckAsync(AccountId, 1, CancellationToken.None));
        Assert.Equal(BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome.Eligible,
            await bff.CheckAsync(AccountId, 1, CancellationToken.None));

        transport.Snapshot = new AccountEligibilitySnapshot(AccountId, "Suspended", 2, false);
        Assert.Equal(OurSpace.Profiles.Application.AccountEligibilityOutcome.Ineligible,
            await profiles.CheckAsync(AccountId, 2, CancellationToken.None));
        Assert.Equal(BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome.Ineligible,
            await bff.CheckAsync(AccountId, 2, CancellationToken.None));

        transport.Snapshot = null;
        Assert.Equal(OurSpace.Profiles.Application.AccountEligibilityOutcome.Missing,
            await profiles.CheckAsync(AccountId, 1, CancellationToken.None));
        Assert.Equal(BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome.Missing,
            await bff.CheckAsync(AccountId, 1, CancellationToken.None));

        transport.Unavailable = true;
        Assert.Equal(OurSpace.Profiles.Application.AccountEligibilityOutcome.Unavailable,
            await profiles.CheckAsync(AccountId, 1, CancellationToken.None));
        Assert.Equal(BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome.Unavailable,
            await bff.CheckAsync(AccountId, 1, CancellationToken.None));
    }

    private const string TestSecret = "test-only-profiles-service-secret-not-for-deployment";

    private static ServiceProvider BuildProvider(ScriptedHandler handler, ManualClock clock)
    {
        var services = new ServiceCollection();
        services.AddHttpClient("eligibility").ConfigurePrimaryHttpMessageHandler(() => handler);
        services.Configure<AccountEligibilitySettings>(settings =>
        {
            settings.Authority = "https://identity.example.test";
            settings.ClientId = ServiceAuthentication.ProfilesClientId;
            settings.ClientSecret = TestSecret;
        });
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<IAccountEligibilityTransport, AccountEligibilityTransport>();
        return services.BuildServiceProvider();
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class StubTransport : IAccountEligibilityTransport
    {
        public AccountEligibilitySnapshot? Snapshot { get; set; }
        public bool Unavailable { get; set; }

        public Task<AccountEligibilitySnapshot?> GetAsync(Guid accountId, long accountVersion, CancellationToken cancellationToken) =>
            Unavailable
                ? Task.FromException<AccountEligibilitySnapshot?>(new AccountEligibilityUnavailableException("unavailable"))
                : Task.FromResult(Snapshot);

        public Task<AccountEligibilitySnapshot?> GetStatusAsync(Guid accountId, CancellationToken cancellationToken) =>
            GetAsync(accountId, 1, cancellationToken);
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        public int TokenRequests { get; private set; }
        public int EligibilityRequests { get; private set; }
        public string LastTokenBody { get; private set; } = string.Empty;
        public string? LastAuthorization { get; private set; }
        public HttpStatusCode EligibilityStatus { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode TokenStatus { get; set; } = HttpStatusCode.OK;
        public bool MalformedEligibility { get; set; }
        public bool MismatchAccountId { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/connect/token")
            {
                TokenRequests++;
                LastTokenBody = await request.Content!.ReadAsStringAsync(cancellationToken);
                if (TokenStatus != HttpStatusCode.OK) return new HttpResponseMessage(TokenStatus);
                var token = "service-token-" + TokenRequests;
                var payload = JsonSerializer.Serialize(new { access_token = token, expires_in = 300, token_type = "Bearer" });
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
            }

            if (path.StartsWith("/internal/v1/accounts/", StringComparison.Ordinal))
            {
                EligibilityRequests++;
                LastAuthorization = request.Headers.Authorization?.ToString();
                if (EligibilityStatus != HttpStatusCode.OK) return new HttpResponseMessage(EligibilityStatus);
                if (MalformedEligibility)
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("not-json", Encoding.UTF8, "application/json") };
                var id = MismatchAccountId ? Guid.NewGuid() : AccountId;
                var payload = JsonSerializer.Serialize(new AccountEligibilitySnapshot(id, "Active", 1, true));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
