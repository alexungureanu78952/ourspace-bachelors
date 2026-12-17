using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OurSpace.Hosting;
using OurSpace.Profiles.Application;

namespace OurSpace.Backend.IntegrationTests;

internal sealed class ProfileApiFactory(
    string connection, bool fakeAuthentication = true, bool fakeEligibility = true) : WebApplicationFactory<Program>
{
    internal TestProfilesAccountEligibilityService Eligibility { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Profiles"] = connection,
            ["Authentication:Authority"] = "https://identity.example.test",
            ["Authentication:Audience"] = "ourspace.profiles",
            ["Eligibility:Authority"] = "https://identity.example.test",
            ["Eligibility:ClientId"] = ServiceAuthentication.ProfilesClientId,
            ["Eligibility:ClientSecret"] = "test-only-profiles-service-secret-not-for-deployment",
            ["Preview:ContentOrigin"] = "https://content.example.test",
        }.Concat(TestBrokerConfiguration.Settings)));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAccountLifecycleQueueConsumer, TestAccountLifecycleQueueConsumer>();
            if (fakeEligibility)
                services.AddScoped<IAccountEligibilityService>(_ => Eligibility);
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
}
