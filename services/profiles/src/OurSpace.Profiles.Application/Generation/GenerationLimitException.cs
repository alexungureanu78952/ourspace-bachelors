namespace OurSpace.Profiles.Application;

/// <summary>The caller has reached a usage limit (HTTP 429).</summary>
public sealed class GenerationLimitException(string message) : Exception(message);
