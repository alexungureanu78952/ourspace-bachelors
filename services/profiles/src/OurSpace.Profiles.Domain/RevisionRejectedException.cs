namespace OurSpace.Profiles.Domain;

/// <summary>A well-formed revision request that the source-bundle or revision rules do not accept (HTTP 422).</summary>
public sealed class RevisionRejectedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
