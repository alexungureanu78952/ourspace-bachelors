extern alias IdentityApi;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using OurSpace.Hosting;
using OurSpace.Identity.Infrastructure;
using OurSpace.Profiles.Application;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

public sealed class AccountLifecycleEnforcementTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Issuer = "https://identity.example.test";
    private const string BffSecret = "test-only-confidential-client-secret-not-for-deployment";
    private const string WorkerSecret = "test-only-worker-client-secret-not-for-deployment";
    private const string ProfilesServiceSecret = "test-only-profiles-service-secret-not-for-deployment";
    private const string BffServiceSecret = "test-only-bff-service-client-secret-not-for-deployment";

    [Fact]
    public async Task ProfilesPrivateRoutesEnforceEligibilityAndAccountVersion()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection);
        using var client = factory.CreateClient();
        var ownerId = Guid.NewGuid();
        client.DefaultRequestHeaders.Add("X-Test-User", ownerId.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Account-Version", "7");

        using var created = await client.PostAsJsonAsync("/api/v1/profiles/", new { displayName = "Live eligibility" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(ownerId, factory.Eligibility.LastAccountId);
        Assert.Equal(7, factory.Eligibility.LastAccountVersion);
        var profileId = (await created.Content.ReadFromJsonAsync<ProfileResponse>())!.Id;

        factory.Eligibility.Outcome = AccountEligibilityOutcome.Ineligible;
        foreach (var path in new[]
        {
            $"/api/v1/profiles/{profileId}",
            $"/api/v1/profiles/{profileId}/content",
            $"/api/v1/profiles/{profileId}/revisions",
            $"/api/v1/profiles/{profileId}/publication",
            "/api/v1/profiles/me",
            "/api/v1/moderation/access",
        })
        {
            using var rejected = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        }

        factory.Eligibility.Outcome = AccountEligibilityOutcome.Missing;
        using (var missing = await client.GetAsync("/api/v1/profiles/me"))
            Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);

        factory.Eligibility.Outcome = AccountEligibilityOutcome.Unavailable;
        using (var unavailable = await client.GetAsync("/api/v1/profiles/me"))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        using (var health = await client.GetAsync("/health/live"))
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        using (var unchanged = await client.PutAsJsonAsync("/api/v1/profiles/me", new { displayName = "Must not save" }))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, unchanged.StatusCode);

        factory.Eligibility.Outcome = AccountEligibilityOutcome.Eligible;
        var recovered = await client.GetFromJsonAsync<ProfileResponse>($"/api/v1/profiles/{profileId}");
        Assert.Equal("Live eligibility", recovered?.DisplayName);

        using var unversioned = factory.CreateClient();
        unversioned.DefaultRequestHeaders.Add("X-Test-User", ownerId.ToString());
        unversioned.DefaultRequestHeaders.Add("X-Test-Account-Version", "omit");
        using var missingVersion = await unversioned.GetAsync("/api/v1/profiles/me");
        Assert.Equal(HttpStatusCode.Unauthorized, missingVersion.StatusCode);

        using var zeroVersion = factory.CreateClient();
        zeroVersion.DefaultRequestHeaders.Add("X-Test-User", ownerId.ToString());
        zeroVersion.DefaultRequestHeaders.Add("X-Test-Account-Version", "0");
        using var invalidVersion = await zeroVersion.GetAsync("/api/v1/profiles/me");
        Assert.Equal(HttpStatusCode.Unauthorized, invalidVersion.StatusCode);
    }

    [Fact]
    public async Task ProfilesEnforceSuspensionReactivationAndStaleVersionAgainstRealIdentity()
    {
        using var rsa = RSA.Create(2048);
        var key = new RsaSecurityKey(rsa) { KeyId = "test-only-key" };
        var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
        configuration.SigningKeys.Add(key);
        await using var identity = IdentityFactory(postgres);
        using var identityClient = identity.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(Issuer) });
        using var identityLive = await identityClient.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, identityLive.StatusCode);

        var email = "enforcement-" + Guid.NewGuid().ToString("N") + "@example.test";
        var accountId = Guid.NewGuid();
        await using (var database = IdentityContext())
        {
            database.Users.Add(new IdentityUserAccount
            {
                Id = accountId,
                UserName = email,
                NormalizedUserName = email.ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                EmailConfirmed = true,
                Status = AccountStatus.Active,
                AccountVersion = 1,
            });
            await database.SaveChangesAsync();
        }

        await using var factory = new ProfileApiFactory(
            postgres.ProfilesConnection, fakeAuthentication: false, fakeEligibility: false);
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Authority"] = Issuer,
                ["Eligibility:Authority"] = Issuer,
            }));
            builder.ConfigureTestServices(services =>
            {
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration));
                services.AddHttpClient("eligibility", client => client.Timeout = TimeSpan.FromSeconds(60))
                    .ConfigurePrimaryHttpMessageHandler(identity.Server.CreateHandler);
            });
        });
        using var client = host.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, accountId, 1));
        using var created = await client.PostAsJsonAsync("/api/v1/profiles/", new { displayName = "Lifecycle" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var profileId = (await created.Content.ReadFromJsonAsync<ProfileResponse>())!.Id;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, accountId, 2));
        using (var stale = await client.GetAsync($"/api/v1/profiles/{profileId}"))
            Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);

        await TransitionAsync(accountId, AccountStatus.Suspended);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, accountId, 2));
        using (var suspended = await client.GetAsync($"/api/v1/profiles/{profileId}"))
            Assert.Equal(HttpStatusCode.Unauthorized, suspended.StatusCode);

        await TransitionAsync(accountId, AccountStatus.Active);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, accountId, 1));
        using (var oldToken = await client.GetAsync($"/api/v1/profiles/{profileId}"))
            Assert.Equal(HttpStatusCode.Unauthorized, oldToken.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, accountId, 2));
        using (var preReactivationToken = await client.GetAsync($"/api/v1/profiles/{profileId}"))
            Assert.Equal(HttpStatusCode.Unauthorized, preReactivationToken.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, accountId, 3));
        using (var reactivated = await client.GetAsync($"/api/v1/profiles/{profileId}"))
            Assert.Equal(HttpStatusCode.OK, reactivated.StatusCode);

        await TransitionAsync(accountId, AccountStatus.DeletionRequested);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, accountId, 4));
        using (var deleting = await client.GetAsync($"/api/v1/profiles/{profileId}"))
            Assert.Equal(HttpStatusCode.Unauthorized, deleting.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, Guid.NewGuid(), 1));
        using (var absent = await client.GetAsync($"/api/v1/profiles/{profileId}"))
            Assert.Equal(HttpStatusCode.Unauthorized, absent.StatusCode);
    }

    [Fact]
    public async Task ProfilesReturn503WithoutGrantingAccessWhenEligibilityAuthorityIsUnavailable()
    {
        await using var factory = new ProfileApiFactory(postgres.ProfilesConnection, fakeEligibility: false);
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services => services.AddHttpClient("eligibility")
                .ConfigurePrimaryHttpMessageHandler(() => new FailingHandler()));
        });
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
        using var response = await client.GetAsync("/api/v1/profiles/me");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var health = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    private static string Token(SecurityKey key, Guid subject, long version) =>
        new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: Issuer,
            audience: "ourspace.profiles",
            claims:
            [
                new Claim("sub", subject.ToString()),
                new Claim("ourspace:account_version", version.ToString(CultureInfo.InvariantCulture)),
            ],
            notBefore: DateTime.UtcNow.AddHours(-1),
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.RsaSha256)));

    private async Task TransitionAsync(Guid accountId, AccountStatus target)
    {
        await using var database = IdentityContext();
        var account = await database.Users.SingleAsync(user => user.Id == accountId);
        if (target == AccountStatus.Suspended) AccountLifecycle.Suspend(account, account.AccountVersion);
        else if (target == AccountStatus.Active) AccountLifecycle.Reactivate(account, account.AccountVersion);
        else if (target == AccountStatus.DeletionRequested) AccountLifecycle.RequestDeletion(account, account.AccountVersion);
        else throw new ArgumentOutOfRangeException(nameof(target));
        await database.SaveChangesAsync();
    }

    private IdentityStoreContext IdentityContext() =>
        new(new DbContextOptionsBuilder<IdentityStoreContext>().UseNpgsql(postgres.IdentityConnection).UseOpenIddict().Options);

    private static WebApplicationFactory<IdentityApi::Program> IdentityFactory(PostgresFixture postgres) =>
        new WebApplicationFactory<IdentityApi::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Identity"] = postgres.IdentityConnection,
                ["Identity:Issuer"] = Issuer,
                ["Identity:BffOrigin"] = "https://app.example.test",
                ["Identity:ClientSecret"] = BffSecret,
                ["Identity:WorkerClientSecret"] = WorkerSecret,
                ["Identity:ProfilesServiceClientSecret"] = ProfilesServiceSecret,
                ["Identity:BffServiceClientSecret"] = BffServiceSecret,
                ["Identity:SocialGraphServiceClientSecret"] = "test-only-social-graph-service-secret-not-for-deployment",
                ["Identity:ContentServiceClientSecret"] = "test-only-content-service-secret-not-for-deployment",
            }.Concat(TestBrokerConfiguration.Settings)));
            builder.ConfigureTestServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.AddSingleton<IAccountLifecyclePublisher, TestAccountLifecyclePublisher>();
                services.AddOpenIddict().AddServer(options => options.AddEphemeralSigningKey().AddEphemeralEncryptionKey());
            });
        });

    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("Eligibility authority is unavailable."));
    }
}
