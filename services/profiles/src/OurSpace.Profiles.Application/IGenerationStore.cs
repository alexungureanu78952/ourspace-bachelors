using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public interface IGenerationStore
{
    Task AddRunAsync(GenerationRun run, CancellationToken cancellationToken);

    /// <summary>Loads the run with its steps, tracked for update.</summary>
    Task<GenerationRun?> FindRunAsync(Guid runId, CancellationToken cancellationToken);

    /// <summary>Atomically claims the oldest claimable run, skipping rows locked by other workers.</summary>
    Task<(GenerationRun Run, GenerationStep Step)?> ClaimNextAsync(string workerId, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>Runs started by the owner since the given instant (any status), for the per-owner daily limit.</summary>
    Task<int> CountRunsSinceAsync(Guid ownerId, DateTimeOffset since, CancellationToken cancellationToken);

    Task<bool> HasActiveRunAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>Persists run changes, plus a new candidate revision and its build job when given, in one transaction.</summary>
    Task SaveAsync(GenerationRun run, ProfileRevision? revision, BuildJob? build, CancellationToken cancellationToken);
}

public sealed class GenerationSettings
{
    public int MaxModelCalls { get; set; } = GenerationRun.DefaultMaxModelCalls;
    public int MaxTokensPerRun { get; set; } = GenerationRun.DefaultMaxTokens;
    public int MaxRunsPerOwnerPerDay { get; set; } = 20;
}

/// <summary>The caller has reached a usage limit (HTTP 429).</summary>
public sealed class GenerationLimitException(string message) : Exception(message);
