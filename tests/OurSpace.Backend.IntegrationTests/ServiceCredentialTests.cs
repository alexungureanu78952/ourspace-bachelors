extern alias IdentityApi;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace OurSpace.Backend.IntegrationTests;

/// <summary>Real OpenIddict client-credentials tokens validated by the real Profiles JWT configuration.</summary>
public sealed class ServiceCredentialTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Issuer = "https://identity.example.test";
    private const string BffSecret = "test-only-confidential-client-secret-not-for-deployment";
    private const string WorkerSecret = "test-only-worker-client-secret-not-for-deployment";

    [Fact]
    public async Task WorkerTokenReachesOnlyWorkerEndpointsAndBrowserClientCannotRequestIt()
    {
        await using var identity = new WebApplicationFactory<IdentityApi::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Identity"] = postgres.IdentityConnection,
                ["Identity:Issuer"] = Issuer,
                ["Identity:BffOrigin"] = "https://app.example.test",
                ["Identity:ClientSecret"] = BffSecret,
                ["Identity:WorkerClientSecret"] = WorkerSecret,
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.AddOpenIddict().AddServer(options => options.AddEphemeralSigningKey().AddEphemeralEncryptionKey());
            });
        });
        using var identityClient = identity.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(Issuer) });

        using var wrongSecret = await TokenAsync(identityClient, "ourspace-worker", "not-the-secret-but-long-enough-000000", "ourspace.worker");
        Assert.NotEqual(HttpStatusCode.OK, wrongSecret.StatusCode);
        using var browserClient = await TokenAsync(identityClient, "ourspace-bff", BffSecret, "ourspace.worker");
        Assert.NotEqual(HttpStatusCode.OK, browserClient.StatusCode);
        using var wrongScope = await TokenAsync(identityClient, "ourspace-worker", WorkerSecret, "ourspace.profiles");
        Assert.NotEqual(HttpStatusCode.OK, wrongScope.StatusCode);

        using var issued = await TokenAsync(identityClient, "ourspace-worker", WorkerSecret, "ourspace.worker");
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var token = (await issued.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString();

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
        using var worker = profilesHost.CreateClient();
        worker.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        using var claim = await worker.PostAsJsonAsync("/internal/v1/build-jobs/claim", new { workerId = "credential-test" });
        Assert.Contains(claim.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.NoContent });
        using var userEndpoint = await worker.GetAsync("/api/v1/profiles/me");
        Assert.Equal(HttpStatusCode.Forbidden, userEndpoint.StatusCode);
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
