using System.Text.Json;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed record GenerationStepSummary(
    int Number, string Kind, string? Outcome, string? Provider, string? Model, int InputTokens, int OutputTokens,
    Guid? RevisionId, string? BuildOutcome);

public sealed record GenerationRunResponse(
    Guid Id, Guid ProfileId, string Status, string Mode, string? TemplateId, int ModelCalls, int MaxModelCalls,
    int TokensUsed, int MaxTokens, bool CancellationRequested, Guid? CurrentRevisionId, Guid? ResultArtifactId,
    IReadOnlyList<BuildDiagnostic> Diagnostics, IReadOnlyList<GenerationStepSummary> Steps,
    DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt, IReadOnlyList<string> Alternatives);

/// <summary>Creator-facing AI generation operations. Ownership always resolves through <see cref="ProfileAccess"/>.</summary>
public sealed class GenerationOperations(
    IProfileStore profiles, IRevisionStore revisions, IGenerationStore generations, ICurrentUser currentUser,
    IAccountEligibilityService eligibility, GenerationSettings settings, TimeProvider clock)
{
    private readonly ProfileAccess access = new(currentUser, profiles, eligibility);

    public async Task<GenerationRunResponse?> StartAsync(
        Guid profileId, string prompt, Guid? baseRevisionId, string mode, string? templateId,
        CancellationToken cancellationToken)
    {
        var (userId, profile) = await access.FindOwnedAsync(profileId, cancellationToken);
        if (profile is null) return null;

        ProfileRevision? baseRevision = null;
        if (baseRevisionId is { } id)
        {
            baseRevision = await revisions.FindAsync(profile.Id, id, cancellationToken)
                ?? throw new GenerationRejectedException("GENERATION_BASE_REVISION", "baseRevisionId must reference a revision of the same profile.");
        }

        var now = clock.GetUtcNow();
        var limits = settings;
        if (await generations.HasActiveRunAsync(profile.Id, cancellationToken))
        {
            throw new GenerationLimitException("A generation is already in progress for this profile.");
        }

        if (await generations.CountRunsSinceAsync(userId, now - TimeSpan.FromDays(1), cancellationToken) >= limits.MaxRunsPerOwnerPerDay)
        {
            throw new GenerationLimitException($"The limit of {limits.MaxRunsPerOwnerPerDay} generations per day has been reached.");
        }

        var run = GenerationRun.Start(Guid.NewGuid(), profile, userId, prompt, baseRevision, now,
            limits.MaxModelCalls, limits.MaxTokensPerRun, mode, templateId);
        await generations.AddRunAsync(run, cancellationToken);
        return ToResponse(run);
    }

    public async Task<GenerationRunResponse?> GetAsync(Guid runId, CancellationToken cancellationToken)
    {
        var run = await FindOwnedRunAsync(runId, cancellationToken);
        return run is null ? null : ToResponse(run);
    }

    public async Task<GenerationRunResponse?> CancelAsync(Guid runId, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var run = await FindOwnedRunAsync(runId, cancellationToken);
            if (run is null) return null;
            run.RequestCancellation(clock.GetUtcNow());
            try
            {
                await generations.SaveAsync(run, null, null, cancellationToken);
                return ToResponse(run);
            }
            catch (ConcurrentUpdateException) when (attempt < 2)
            {
                // A worker report won the race; re-read and apply the request again.
            }
        }
    }

    private async Task<GenerationRun?> FindOwnedRunAsync(Guid runId, CancellationToken cancellationToken)
    {
        var userId = await access.RequireUserAsync(cancellationToken);
        var run = await generations.FindRunAsync(runId, cancellationToken);
        if (run is null) return null;
        var profile = await access.FindOwnedForUserAsync(userId, run.ProfileId, cancellationToken);
        return profile is null ? null : run;
    }

    internal static GenerationRunResponse ToResponse(GenerationRun run) => new(
        run.Id, run.ProfileId, StatusName(run.Status), run.Mode, run.TemplateId, run.ModelCalls, run.MaxModelCalls,
        run.TokensUsed, run.MaxTokens, run.CancellationRequested, run.CurrentRevisionId, run.ResultArtifactId,
        JsonSerializer.Deserialize<List<BuildDiagnostic>>(run.IsTerminal ? run.Diagnostics : run.Feedback, BuildOperations.Json) ?? [],
        run.Steps.OrderBy(s => s.Number).Select(s => new GenerationStepSummary(
            s.Number, s.Kind, s.Outcome, s.Provider, s.Model, s.InputTokens, s.OutputTokens, s.RevisionId, s.BuildOutcome)).ToList(),
        run.CreatedAt, run.CompletedAt,
        JsonSerializer.Deserialize<List<string>>(run.Alternatives, BuildOperations.Json) ?? []);

    internal static string StatusName(GenerationRunStatus status) => status.ToString().ToLowerInvariant();
}
