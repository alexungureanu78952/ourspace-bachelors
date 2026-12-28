extern alias BffApi;
extern alias IdentityApi;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OurSpace.Hosting;
using OurSpace.Identity.Infrastructure;
using OurSpace.Profiles.Application;
using OurSpace.SocialGraph.Application;
using OurSpace.SocialGraph.Infrastructure;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

/// <summary>Real OpenIddict client-credentials tokens and the internal account-eligibility endpoint.</summary>
public sealed class ServiceCredentialTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Issuer = "https://identity.example.test";
    private const string BffSecret = "test-only-confidential-client-secret-not-for-deployment";
    private const string WorkerSecret = "test-only-worker-client-secret-not-for-deployment";
    private const string ProfilesServiceSecret = "test-only-profiles-service-secret-not-for-deployment";
    private const string BffServiceSecret = "test-only-bff-service-client-secret-not-for-deployment";
    private const string SocialGraphServiceSecret = "test-only-social-graph-service-secret-not-for-deployment";
    private const string ContentServiceSecret = "test-only-content-service-secret-not-for-deployment";

    [Fact]
    public async Task ServiceTokensAreScopedAndEligibilityEndpointIsAuthoritative()
    {
        await using var identity = IdentityFactory(postgres);
        using var identityClient = identity.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(Issuer) });

        using var wrongSecret = await TokenAsync(identityClient, "ourspace-worker", "not-the-secret-but-long-enough-000000", "ourspace.worker");
        Assert.NotEqual(HttpStatusCode.OK, wrongSecret.StatusCode);
        using var browserWorker = await TokenAsync(identityClient, "ourspace-bff", BffSecret, "ourspace.worker");
        Assert.NotEqual(HttpStatusCode.OK, browserWorker.StatusCode);
        using var browserEligibility = await TokenAsync(identityClient, "ourspace-bff", BffSecret, ServiceAuthentication.EligibilityScope);
        Assert.NotEqual(HttpStatusCode.OK, browserEligibility.StatusCode);
        using var workerEligibility = await TokenAsync(identityClient, "ourspace-worker", WorkerSecret, ServiceAuthentication.EligibilityScope);
        Assert.NotEqual(HttpStatusCode.OK, workerEligibility.StatusCode);
        using var workerProfiles = await TokenAsync(identityClient, "ourspace-worker", WorkerSecret, "ourspace.profiles");
        Assert.NotEqual(HttpStatusCode.OK, workerProfiles.StatusCode);
        using var workerContent = await TokenAsync(identityClient, "ourspace-worker", WorkerSecret, ServiceAuthentication.ContentScope);
        Assert.NotEqual(HttpStatusCode.OK, workerContent.StatusCode);
        var contentWorkerToken = await IssueTokenAsync(identityClient, ServiceAuthentication.WorkerClientId,
            WorkerSecret, ServiceAuthentication.ContentWorkerScope);
        Assert.False(string.IsNullOrEmpty(contentWorkerToken));
        using var workerBothScopes = await TokenAsync(identityClient, ServiceAuthentication.WorkerClientId, WorkerSecret,
            "ourspace.worker " + ServiceAuthentication.ContentWorkerScope);
        Assert.NotEqual(HttpStatusCode.OK, workerBothScopes.StatusCode);
        using var profilesWorker = await TokenAsync(identityClient, ServiceAuthentication.ProfilesClientId, ProfilesServiceSecret, "ourspace.worker");
        Assert.NotEqual(HttpStatusCode.OK, profilesWorker.StatusCode);
        using var profilesScope = await TokenAsync(identityClient, ServiceAuthentication.ProfilesClientId, ProfilesServiceSecret, "ourspace.profiles");
        Assert.NotEqual(HttpStatusCode.OK, profilesScope.StatusCode);
        using var bffServiceWorker = await TokenAsync(identityClient, ServiceAuthentication.BffClientId, BffServiceSecret, "ourspace.worker");
        Assert.NotEqual(HttpStatusCode.OK, bffServiceWorker.StatusCode);
        using var wrongServiceSecret = await TokenAsync(identityClient, ServiceAuthentication.ProfilesClientId, BffServiceSecret, ServiceAuthentication.EligibilityScope);
        Assert.NotEqual(HttpStatusCode.OK, wrongServiceSecret.StatusCode);
        using var socialGraphWorker = await TokenAsync(identityClient,
            ServiceAuthentication.SocialGraphServiceClientId, SocialGraphServiceSecret, "ourspace.worker");
        Assert.NotEqual(HttpStatusCode.OK, socialGraphWorker.StatusCode);
        using var socialGraphProfiles = await TokenAsync(identityClient,
            ServiceAuthentication.SocialGraphServiceClientId, SocialGraphServiceSecret, "ourspace.profiles");
        Assert.NotEqual(HttpStatusCode.OK, socialGraphProfiles.StatusCode);
        using var socialGraphWrongSecret = await TokenAsync(identityClient,
            ServiceAuthentication.SocialGraphServiceClientId, BffServiceSecret, ServiceAuthentication.EligibilityScope);
        Assert.NotEqual(HttpStatusCode.OK, socialGraphWrongSecret.StatusCode);

        var profilesToken = await IssueTokenAsync(identityClient, ServiceAuthentication.ProfilesClientId, ProfilesServiceSecret, ServiceAuthentication.EligibilityScope);
        var bffToken = await IssueTokenAsync(identityClient, ServiceAuthentication.BffClientId, BffServiceSecret, ServiceAuthentication.EligibilityScope);
        var socialGraphToken = await IssueTokenAsync(identityClient,
            ServiceAuthentication.SocialGraphServiceClientId, SocialGraphServiceSecret, ServiceAuthentication.EligibilityScope);
        var workerToken = await IssueTokenAsync(identityClient, "ourspace-worker", WorkerSecret, "ourspace.worker");
        var contentToken = await IssueTokenAsync(identityClient,
            ServiceAuthentication.ContentServiceClientId, ContentServiceSecret, ServiceAuthentication.EligibilityScope);
        var contentGraphToken = await IssueTokenAsync(identityClient,
            ServiceAuthentication.ContentServiceClientId, ContentServiceSecret, ServiceAuthentication.SocialGraphAuthorizationScope);
        foreach (var rejected in new[]
                 {
                     await TokenAsync(identityClient, ServiceAuthentication.ContentServiceClientId, ContentServiceSecret, "ourspace.content"),
                     await TokenAsync(identityClient, ServiceAuthentication.ContentServiceClientId, ContentServiceSecret, "ourspace.profiles"),
                     await TokenAsync(identityClient, ServiceAuthentication.ContentServiceClientId, ServiceAuthentication.ContentServiceClientId, ServiceAuthentication.EligibilityScope),
                     await TokenAsync(identityClient, ServiceAuthentication.ProfilesClientId, ProfilesServiceSecret, ServiceAuthentication.SocialGraphAuthorizationScope),
                     await TokenAsync(identityClient, ServiceAuthentication.SocialGraphServiceClientId, SocialGraphServiceSecret, ServiceAuthentication.SocialGraphAuthorizationScope),
                 })
        {
            using (rejected) Assert.NotEqual(HttpStatusCode.OK, rejected.StatusCode);
        }

        using (var contentEligibility = await identityClient.SendAsync(Request(contentToken, $"/internal/v1/accounts/{Guid.NewGuid()}/eligibility?accountVersion=1")))
            Assert.Equal(HttpStatusCode.NotFound, contentEligibility.StatusCode);
        using (var contentGraphRejected = await identityClient.SendAsync(Request(contentGraphToken, $"/internal/v1/accounts/{Guid.NewGuid()}/eligibility?accountVersion=1")))
            Assert.Contains(contentGraphRejected.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });

        var email = "eligibility-" + Guid.NewGuid().ToString("N") + "@example.test";
        var accountId = await SeedAccountAsync(email, AccountStatus.Active, emailConfirmed: true);
        using (var profilesRequest = Request(profilesToken, $"/internal/v1/accounts/{accountId}/eligibility?accountVersion=1"))
        {
            using var response = await identityClient.SendAsync(profilesRequest);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain(email, body, StringComparison.OrdinalIgnoreCase);
            using var json = JsonDocument.Parse(body);
            Assert.Equal(accountId, json.RootElement.GetProperty("accountId").GetGuid());
            Assert.Equal("Active", json.RootElement.GetProperty("status").GetString());
            Assert.Equal(1, json.RootElement.GetProperty("version").GetInt64());
            Assert.True(json.RootElement.GetProperty("eligible").GetBoolean());
        }

        using (var stale = await identityClient.SendAsync(Request(profilesToken, $"/internal/v1/accounts/{accountId}/eligibility?accountVersion=2")))
        {
            Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
            using var json = JsonDocument.Parse(await stale.Content.ReadAsStringAsync());
            Assert.False(json.RootElement.GetProperty("eligible").GetBoolean());
        }

        using (var missingVersion = await identityClient.SendAsync(Request(profilesToken, $"/internal/v1/accounts/{accountId}/eligibility")))
            Assert.Equal(HttpStatusCode.BadRequest, missingVersion.StatusCode);
        using (var missingAccount = await identityClient.SendAsync(Request(profilesToken, $"/internal/v1/accounts/{Guid.NewGuid()}/eligibility?accountVersion=1")))
            Assert.Equal(HttpStatusCode.NotFound, missingAccount.StatusCode);
        using (var workerOnEligibility = await identityClient.SendAsync(Request(workerToken, $"/internal/v1/accounts/{accountId}/eligibility?accountVersion=1")))
            Assert.Contains(workerOnEligibility.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
        using (var status = await identityClient.SendAsync(Request(socialGraphToken, $"/internal/v1/accounts/{accountId}/status")))
        {
            Assert.Equal(HttpStatusCode.OK, status.StatusCode);
            var body = await status.Content.ReadAsStringAsync();
            Assert.DoesNotContain(email, body, StringComparison.OrdinalIgnoreCase);
            using var json = JsonDocument.Parse(body);
            Assert.Equal(accountId, json.RootElement.GetProperty("accountId").GetGuid());
            Assert.Equal("Active", json.RootElement.GetProperty("status").GetString());
            Assert.Equal(1, json.RootElement.GetProperty("version").GetInt64());
            Assert.True(json.RootElement.GetProperty("eligible").GetBoolean());
        }

        using (var missingStatus = await identityClient.SendAsync(Request(socialGraphToken, $"/internal/v1/accounts/{Guid.NewGuid()}/status")))
            Assert.Equal(HttpStatusCode.NotFound, missingStatus.StatusCode);
        using (var workerOnStatus = await identityClient.SendAsync(Request(workerToken, $"/internal/v1/accounts/{accountId}/status")))
            Assert.Contains(workerOnStatus.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });

        await SetStatusAsync(accountId, AccountStatus.Suspended, 1);
        using (var suspended = await identityClient.SendAsync(Request(bffToken, $"/internal/v1/accounts/{accountId}/eligibility?accountVersion=2")))
        {
            Assert.Equal(HttpStatusCode.OK, suspended.StatusCode);
            using var json = JsonDocument.Parse(await suspended.Content.ReadAsStringAsync());
            Assert.Equal("Suspended", json.RootElement.GetProperty("status").GetString());
            Assert.False(json.RootElement.GetProperty("eligible").GetBoolean());
        }

        var unconfirmedEmail = "unconfirmed-" + Guid.NewGuid().ToString("N") + "@example.test";
        var unconfirmedId = await SeedAccountAsync(unconfirmedEmail, AccountStatus.Active, emailConfirmed: false);
        using (var unconfirmed = await identityClient.SendAsync(Request(profilesToken, $"/internal/v1/accounts/{unconfirmedId}/eligibility?accountVersion=1")))
        {
            Assert.Equal(HttpStatusCode.OK, unconfirmed.StatusCode);
            using var json = JsonDocument.Parse(await unconfirmed.Content.ReadAsStringAsync());
            Assert.False(json.RootElement.GetProperty("eligible").GetBoolean());
        }

        await using var profiles = new ProfileApiFactory(postgres.ProfilesConnection, fakeAuthentication: false);
        await using var profilesHost = profiles.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Authority"] = Issuer,
            }));
            builder.ConfigureTestServices(services => services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme,
                options => options.BackchannelHttpHandler = identity.Server.CreateHandler()));
        });
        using var profilesApi = profilesHost.CreateClient();
        profilesApi.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", profilesToken);
        using var wrongAudience = await profilesApi.GetAsync("/api/v1/profiles/me");
        Assert.Equal(HttpStatusCode.Unauthorized, wrongAudience.StatusCode);

        profilesApi.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var claim = await profilesApi.PostAsJsonAsync("/internal/v1/build-jobs/claim", new { workerId = "credential-test" });
        Assert.Contains(claim.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.NoContent });
        using var userEndpoint = await profilesApi.GetAsync("/api/v1/profiles/me");
        Assert.Equal(HttpStatusCode.Forbidden, userEndpoint.StatusCode);
    }

    [Fact]
    public async Task ContentServiceCredentialCallsSocialGraphAuthorizationWithRealToken()
    {
        await using var identity = IdentityFactory(postgres);
        using var identityClient = identity.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(Issuer) });
        var contentGraphToken = await IssueTokenAsync(identityClient,
            ServiceAuthentication.ContentServiceClientId, ContentServiceSecret,
            ServiceAuthentication.SocialGraphAuthorizationScope);

        var graphConnection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var database = new SocialGraphDbContext(new DbContextOptionsBuilder<SocialGraphDbContext>()
            .UseNpgsql(graphConnection).Options))
        {
            await database.Database.MigrateAsync();
        }

        await using var graph = new SocialGraphApiFactory(graphConnection, fakeAuthentication: false);
        await using var graphHost = graph.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Authentication:Authority"] = Issuer,
                    ["Eligibility:Authority"] = Issuer,
                }));
            builder.ConfigureTestServices(services =>
                services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme,
                    options => options.BackchannelHttpHandler = identity.Server.CreateHandler()));
        });
        using var graphClient = graphHost.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post,
            "/internal/v1/social-graph/authorization/relationships");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", contentGraphToken);
        request.Content = JsonContent.Create(new
        {
            viewerId = Guid.NewGuid(),
            targetIds = new[] { Guid.NewGuid() },
        });
        using var response = await graphClient.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(1, json.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task InternalServiceEndpointsAreExemptFromThePublicPerIpRateLimit()
    {
        await using var identity = IdentityFactory(postgres);
        using var identityClient = identity.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri(Issuer) });
        var accountId = await SeedAccountAsync(
            "internal-rate-" + Guid.NewGuid().ToString("N") + "@example.test",
            AccountStatus.Active, emailConfirmed: true);
        var token = await IssueTokenAsync(identityClient,
            ServiceAuthentication.SocialGraphServiceClientId, SocialGraphServiceSecret,
            ServiceAuthentication.EligibilityScope);

        // Public traffic is limited to 100 requests/minute per remote IP; normal private UI traffic can
        // produce more eligibility checks than that through a service identity.
        for (var attempt = 0; attempt < 105; attempt++)
        {
            using var response = await identityClient.SendAsync(Request(
                token, $"/internal/v1/accounts/{accountId}/status"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task ProfilesAndBffEligibilityAdaptersUseTheirOwnServiceCredentials()
    {
        await using var identity = IdentityFactory(postgres);
        using var identityClient = identity.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(Issuer) });
        using var live = await identityClient.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        var accountId = await SeedAccountAsync(
            "adapter-" + Guid.NewGuid().ToString("N") + "@example.test", AccountStatus.Active, emailConfirmed: true);

        await using var profiles = new ProfileApiFactory(postgres.ProfilesConnection, fakeEligibility: false);
        await using var profilesHost = profiles.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Eligibility:Authority"] = Issuer,
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient("eligibility", client => client.Timeout = TimeSpan.FromSeconds(60))
                    .ConfigurePrimaryHttpMessageHandler(identity.Server.CreateHandler);
            });
        });
        using (var scope = profilesHost.Services.CreateScope())
        {
            var eligibility = scope.ServiceProvider.GetRequiredService<IAccountEligibilityService>();
            Assert.Equal(Profiles.Application.AccountEligibilityOutcome.Eligible, await eligibility.CheckAsync(accountId, 1, CancellationToken.None));
            Assert.Equal(Profiles.Application.AccountEligibilityOutcome.Ineligible, await eligibility.CheckAsync(accountId, 2, CancellationToken.None));
            Assert.Equal(Profiles.Application.AccountEligibilityOutcome.Missing, await eligibility.CheckAsync(Guid.NewGuid(), 1, CancellationToken.None));
        }

        await using var bff = new WebApplicationFactory<BffApi::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Bff"] = postgres.BffConnection,
                ["Bff:Authority"] = Issuer,
                ["Bff:ClientSecret"] = BffSecret,
                ["Bff:ProfilesOrigin"] = "https://profiles.example.test",
                ["Bff:SocialGraphOrigin"] = "https://graph.example.test",
                ["Bff:ContentOrigin"] = "https://content.example.test",
                ["Bff:ContentServiceOrigin"] = "https://content-api.example.test",
                ["Eligibility:Authority"] = Issuer,
                ["Eligibility:ClientId"] = ServiceAuthentication.BffClientId,
                ["Eligibility:ClientSecret"] = BffServiceSecret,
            }.Concat(TestBrokerConfiguration.Settings)));
            builder.ConfigureTestServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.AddSingleton<IAccountLifecycleQueueConsumer, TestAccountLifecycleQueueConsumer>();
                services.AddHttpClient("eligibility", client => client.Timeout = TimeSpan.FromSeconds(60))
                    .ConfigurePrimaryHttpMessageHandler(identity.Server.CreateHandler);
            });
        });
        using (var scope = bff.Services.CreateScope())
        {
            var eligibility = scope.ServiceProvider.GetRequiredService<BffApi::OurSpace.Bff.Api.IAccountEligibilityService>();
            Assert.Equal(BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome.Eligible,
                await eligibility.CheckAsync(accountId, 1, CancellationToken.None));
            Assert.Equal(BffApi::OurSpace.Bff.Api.AccountEligibilityOutcome.Ineligible,
                await eligibility.CheckAsync(accountId, 2, CancellationToken.None));
        }

        var graphConnection = Pg.Test(await postgres.CreateDatabaseAsync());
        await using (var database = new SocialGraphDbContext(new DbContextOptionsBuilder<SocialGraphDbContext>()
            .UseNpgsql(graphConnection).Options))
        {
            await database.Database.MigrateAsync();
        }

        await using var graph = new SocialGraphApiFactory(graphConnection, fakeAuthentication: false, fakeEligibility: false);
        await using var graphHost = graph.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Authority"] = Issuer,
                ["Eligibility:Authority"] = Issuer,
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient("eligibility", client => client.Timeout = TimeSpan.FromSeconds(60))
                    .ConfigurePrimaryHttpMessageHandler(identity.Server.CreateHandler);
            });
        });
        using (var scope = graphHost.Services.CreateScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<IIdentityAccountClient>();
            Assert.Equal(SocialGraph.Application.AccountEligibilityOutcome.Eligible,
                await accounts.CheckAsync(accountId, 1, CancellationToken.None));
            Assert.Equal(SocialGraph.Application.AccountEligibilityOutcome.Ineligible,
                await accounts.CheckAsync(accountId, 2, CancellationToken.None));
            Assert.Equal(SocialGraph.Application.AccountEligibilityOutcome.Missing,
                await accounts.CheckAsync(Guid.NewGuid(), 1, CancellationToken.None));
            var status = await accounts.GetStatusAsync(accountId, CancellationToken.None);
            Assert.Equal(RemoteAccountLookupOutcome.Found, status.Outcome);
            Assert.True(status.Account!.Eligible);
        }
    }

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
                ["Identity:SocialGraphServiceClientSecret"] = SocialGraphServiceSecret,
                ["Identity:ContentServiceClientSecret"] = ContentServiceSecret,
            }.Concat(TestBrokerConfiguration.Settings)));
            builder.ConfigureTestServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.AddSingleton<IAccountLifecyclePublisher, TestAccountLifecyclePublisher>();
                services.AddOpenIddict().AddServer(options => options.AddEphemeralSigningKey().AddEphemeralEncryptionKey());
            });
        });

    private async Task<Guid> SeedAccountAsync(string email, AccountStatus status, bool emailConfirmed)
    {
        var id = Guid.NewGuid();
        await using var database = IdentityContext();
        database.Users.Add(new IdentityUserAccount
        {
            Id = id,
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = emailConfirmed,
            Status = status,
            AccountVersion = 1,
        });
        await database.SaveChangesAsync();
        return id;
    }

    private async Task SetStatusAsync(Guid id, AccountStatus target, long expectedVersion)
    {
        await using var database = IdentityContext();
        var account = await database.Users.SingleAsync(user => user.Id == id);
        if (target == AccountStatus.Suspended) AccountLifecycle.Suspend(account, expectedVersion);
        else throw new ArgumentOutOfRangeException(nameof(target));
        await database.SaveChangesAsync();
    }

    private IdentityStoreContext IdentityContext() =>
        new(new DbContextOptionsBuilder<IdentityStoreContext>().UseNpgsql(postgres.IdentityConnection).UseOpenIddict().Options);

    private static HttpRequestMessage Request(string token, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static async Task<string> IssueTokenAsync(HttpClient client, string clientId, string secret, string scope)
    {
        using var response = await TokenAsync(client, clientId, secret, scope);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString()!;
    }

    private static Task<HttpResponseMessage> TokenAsync(HttpClient client, string clientId, string secret, string scope) =>
        client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
            ["client_secret"] = secret,
            ["scope"] = scope,
        }));
}
