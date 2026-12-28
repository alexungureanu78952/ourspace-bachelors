namespace OurSpace.Bff.Api;

public sealed class BffSettings
{
    public string Authority { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string ProfilesOrigin { get; set; } = string.Empty;
    public string SocialGraphOrigin { get; set; } = string.Empty;
    public string ContentServiceOrigin { get; set; } = string.Empty;

    /// <summary>Origin serving sandboxed profile previews; allowed as frame-src and nothing else.</summary>
    public string ContentOrigin { get; set; } = string.Empty;
}
