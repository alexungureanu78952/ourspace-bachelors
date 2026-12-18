namespace OurSpace.Profiles.Domain;

/// <summary>A generation request the rules do not accept (HTTP 422).</summary>
public sealed class GenerationRejectedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
