namespace OurSpace.Identity.Api;

public sealed class IdentityProtocolSettings
{
    public string Issuer { get; set; } = string.Empty;
    public string BffOrigin { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>Secret of the build worker's client-credentials client (service-to-service only).</summary>
    public string WorkerClientSecret { get; set; } = string.Empty;

    /// <summary>Secret of the Profiles service's client-credentials client (account eligibility only).</summary>
    public string ProfilesServiceClientSecret { get; set; } = string.Empty;

    /// <summary>Secret of the BFF service's own client-credentials client (account eligibility only).</summary>
    public string BffServiceClientSecret { get; set; } = string.Empty;

    /// <summary>Secret of the social-graph service's client-credentials client (account eligibility only).</summary>
    public string SocialGraphServiceClientSecret { get; set; } = string.Empty;

    /// <summary>Secret of the content service's client-credentials client (eligibility and graph authorization).</summary>
    public string ContentServiceClientSecret { get; set; } = string.Empty;

    public const string ClientId = "ourspace-bff";
    public const string WorkerClientId = "ourspace-worker";
    public const string ProfilesScope = "ourspace.profiles";

    /// <summary>Scope for the Profiles internal build-worker API. Only the worker client may request it.</summary>
    public const string WorkerScope = "ourspace.worker";
}
