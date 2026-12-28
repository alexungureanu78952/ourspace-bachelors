using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OurSpace.Hosting;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace OurSpace.Identity.Api;

public sealed class IdentityClientRegistration(IServiceProvider services) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var settings = scope.ServiceProvider.GetRequiredService<IOptions<IdentityProtocolSettings>>().Value;
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = IdentityProtocolSettings.ClientId,
            ClientSecret = settings.ClientSecret,
            ClientType = ClientTypes.Confidential,
            ConsentType = ConsentTypes.Implicit,
            DisplayName = "OurSpace trusted browser backend",
        };
        descriptor.RedirectUris.Add(new Uri(settings.BffOrigin + "/signin-oidc"));
        descriptor.PostLogoutRedirectUris.Add(new Uri(settings.BffOrigin + "/signout-callback-oidc"));
        descriptor.Permissions.UnionWith([
            Permissions.Endpoints.Authorization, Permissions.Endpoints.Token, Permissions.Endpoints.EndSession,
            Permissions.GrantTypes.AuthorizationCode, Permissions.GrantTypes.RefreshToken,
            Permissions.ResponseTypes.Code, Permissions.Scopes.Profile,
            Permissions.Prefixes.Scope + IdentityProtocolSettings.ProfilesScope,
            Permissions.Prefixes.Scope + ServiceAuthentication.SocialGraphScope,
            Permissions.Prefixes.Scope + ServiceAuthentication.ContentScope,
        ]);
        descriptor.Requirements.Add(Requirements.Features.ProofKeyForCodeExchange);
        await UpsertAsync(manager, descriptor, cancellationToken);

        // Service client for the build worker: token endpoint and client credentials only, one scope, no user flows.
        var worker = new OpenIddictApplicationDescriptor
        {
            ClientId = IdentityProtocolSettings.WorkerClientId,
            ClientSecret = settings.WorkerClientSecret,
            ClientType = ClientTypes.Confidential,
            DisplayName = "OurSpace build worker",
        };
        worker.Permissions.UnionWith([
            Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials,
            Permissions.Prefixes.Scope + IdentityProtocolSettings.WorkerScope,
            Permissions.Prefixes.Scope + ServiceAuthentication.ContentWorkerScope,
        ]);
        await UpsertAsync(manager, worker, cancellationToken);

        // Separate service clients for Profiles and the BFF. Each can request only the eligibility scope,
        // and neither is the browser BFF client, so browser flows can never obtain that scope.
        await UpsertAsync(manager, EligibilityClient(
            ServiceAuthentication.ProfilesClientId,
            settings.ProfilesServiceClientSecret,
            "OurSpace profiles service"), cancellationToken);
        await UpsertAsync(manager, EligibilityClient(
            ServiceAuthentication.BffClientId,
            settings.BffServiceClientSecret,
            "OurSpace BFF service"), cancellationToken);
        await UpsertAsync(manager, EligibilityClient(
            ServiceAuthentication.SocialGraphServiceClientId,
            settings.SocialGraphServiceClientSecret,
            "OurSpace social-graph service"), cancellationToken);

        var content = new OpenIddictApplicationDescriptor
        {
            ClientId = ServiceAuthentication.ContentServiceClientId,
            ClientSecret = settings.ContentServiceClientSecret,
            ClientType = ClientTypes.Confidential,
            DisplayName = "OurSpace content service",
        };
        content.Permissions.UnionWith([
            Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials,
            Permissions.Prefixes.Scope + ServiceAuthentication.EligibilityScope,
            Permissions.Prefixes.Scope + ServiceAuthentication.SocialGraphAuthorizationScope,
        ]);
        await UpsertAsync(manager, content, cancellationToken);
    }

    private static OpenIddictApplicationDescriptor EligibilityClient(string clientId, string secret, string displayName)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            ClientSecret = secret,
            ClientType = ClientTypes.Confidential,
            DisplayName = displayName,
        };
        descriptor.Permissions.UnionWith([
            Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials,
            Permissions.Prefixes.Scope + ServiceAuthentication.EligibilityScope,
        ]);
        return descriptor;
    }

    private static async Task UpsertAsync(IOpenIddictApplicationManager manager, OpenIddictApplicationDescriptor descriptor, CancellationToken cancellationToken)
    {
        var existing = await manager.FindByClientIdAsync(descriptor.ClientId!, cancellationToken);
        if (existing is null)
        {
            await manager.CreateAsync(descriptor, cancellationToken);
        }
        else
        {
            await manager.UpdateAsync(existing, descriptor, cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
