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
