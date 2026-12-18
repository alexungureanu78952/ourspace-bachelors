namespace OurSpace.Profiles.Domain;

public enum GenerationRunStatus
{
    /// <summary>Waiting for a worker to make the next model call (initial generation or a repair).</summary>
    Queued,

    /// <summary>A worker holds the lease and is calling the model.</summary>
    Generating,

    /// <summary>A candidate revision is being validated by an ordinary build job; no lease is held.</summary>
    Building,

    Succeeded,
    Failed,

    /// <summary>The model-call or token budget ran out before a valid layout was produced.</summary>
    Exhausted,

    Cancelled,
}

public enum GenerationStepOutcome
{
    /// <summary>The model produced a well-formed candidate; it became a revision and a build job.</summary>
    Candidate,

    /// <summary>The model's reply could not be used as a source bundle (malformed, oversized, refused).</summary>
    InvalidOutput,

    /// <summary>The provider call itself failed (network, rate limit, authentication, server error).</summary>
    ProviderError,
}

/// <summary>What a worker reports after one model call. Token counts are as reported by the provider.</summary>
public sealed record GenerationStepReport(
    string Provider, string Model, string PromptVersion, int InputTokens, int OutputTokens, int LatencyMs, string Diagnostics);
