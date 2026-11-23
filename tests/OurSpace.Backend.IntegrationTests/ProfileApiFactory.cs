using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace OurSpace.Backend.IntegrationTests;

internal sealed class ProfileApiFactory(string connection, bool fakeAuthentication = true) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Profiles"] = connection,
            ["Authentication:Authority"] = "https://identity.example.test",
            ["Authentication:Audience"] = "ourspace.profiles",
            ["Preview:ContentOrigin"] = "https://content.example.test",
            ["Moderation:ModeratorUserIds:0"] = "11111111-1111-1111-1111-111111111111",
        }));
        if (fakeAuthentication)
        {
            builder.ConfigureTestServices(services =>
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName;
                    options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
                    options.DefaultForbidScheme = TestAuthenticationHandler.SchemeName;
                }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, _ => { }));
        }
    }
}
