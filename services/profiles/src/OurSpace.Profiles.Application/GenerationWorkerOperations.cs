using System.Text;
using System.Text.Json;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

/// <summary>
/// Everything a worker needs for one model call. The previous source and feedback drive repairs. Profile data
/// (display name, bio, sections) is deliberately absent: layouts bind it at render time, so it never needs to reach
/// the generator or the model provider (data minimization, ADR-015).
/// </summary>
public sealed record GenerationContentItem(string Type, string Id);

public sealed record GenerationClaim(
    Guid RunId, int StepNumber, string Kind, string Mode, string? TemplateId, long FencingToken,
    DateTimeOffset LeaseExpiresAt, string Prompt, SourceBundleDto? PreviousSource,
    IReadOnlyList<GenerationContentItem> Content, IReadOnlyList<BuildDiagnostic> Feedback, int RemainingTokens);

public sealed record GenerationLease(DateTimeOffset LeaseExpiresAt, bool CancellationRequested);

public enum GenerationReportOutcome
{
    Candidate,
    InvalidOutput,
    ProviderError,
}

public sealed record GenerationReport(
    long FencingToken, GenerationReportOutcome Outcome, bool Transient, string Provider, string Model, string PromptVersion,
    int InputTokens, int OutputTokens, int LatencyMs, IReadOnlyList<BuildDiagnostic> Diagnostics,
    string? Authoring, string? ProfileJson, string? ProfileTsx, string? StylesCss,
    IReadOnlyList<string>? Alternatives = null);

/// <summary>Internal model-call protocol for generation workers. Callers are authorized as workers at the transport boundary.</summary>
public sealed class GenerationWorkerOperations(
    IProfileStore profiles, IRevisionStore revisions, IGenerationStore generations, TimeProvider clock)
{
    /// <summary>Covers a slow model call; workers heartbeat while waiting for the provider.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(120);

    public async Task<GenerationClaim?> ClaimAsync(string workerId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(workerId) || workerId.Length > 100 || workerId.Any(char.IsControl))
        {
            throw new InvalidWorkerResultException("workerId must be 1-100 printable characters.");
        }

        var claimed = await generations.ClaimNextAsync(workerId, clock.GetUtcNow(), Lease, cancellationToken);
        if (claimed is not { } found) return null;
        var (run, step) = found;

        SourceBundleDto? previous = null;
        if ((run.CurrentRevisionId ?? run.BaseRevisionId) is { } previousId &&
            await revisions.FindAsync(run.ProfileId, previousId, cancellationToken) is { } revision)
        {
            previous = RevisionOperations.ToSourceDto(revision);
        }

        // Only opaque ids and collection types cross this boundary; the text stays in Profiles (ADR-015).
        var profile = await profiles.FindAsync(run.ProfileId, cancellationToken)
            ?? throw new InvalidOperationException("A generation run's profile is missing.");
        var content = profile.GetContent();
        var catalog = content.Sections.Select(item => new GenerationContentItem("section", item.Id))
            .Concat(content.Lists.Select(item => new GenerationContentItem("list", item.Id)))
            .Concat(content.Facts.Select(item => new GenerationContentItem("facts", item.Id)))
            .ToList();
        if ((content.Links ?? []).Count > 0) catalog.Add(new GenerationContentItem("links", "links"));
        // Presence only: neither the image, asset id nor alt text is exposed to the generator.
        if (content.Avatar is not null) catalog.Add(new GenerationContentItem("avatar", "avatar"));

        return new GenerationClaim(run.Id, step.Number, step.Kind, run.Mode, run.TemplateId, run.FencingToken,
            run.LeaseExpiresAt!.Value, run.Prompt, previous, catalog,
            JsonSerializer.Deserialize<List<BuildDiagnostic>>(run.Feedback, BuildOperations.Json) ?? [],
            Math.Max(0, run.MaxTokens - run.TokensUsed));
    }

    public async Task<GenerationLease> HeartbeatAsync(Guid runId, long fencingToken, CancellationToken cancellationToken)
    {
        var run = await generations.FindRunAsync(runId, cancellationToken) ?? throw new StaleLeaseException("Unknown run.");
        run.Heartbeat(fencingToken, clock.GetUtcNow(), Lease);
        await SaveOrStaleAsync(run, null, null, cancellationToken);
        return new GenerationLease(run.LeaseExpiresAt!.Value, run.CancellationRequested);
    }

    /// <summary>Records one model call. Idempotent for a retried report of an already recorded step.</summary>
    public async Task<GenerationRunResponse> ReportAsync(Guid runId, GenerationReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        var diagnostics = WorkerOperations.NormalizeDiagnostics(report.Diagnostics);
        if (!Label(report.Provider) || !Label(report.Model) || !Label(report.PromptVersion) ||
            report.InputTokens is < 0 or > 10_000_000 || report.OutputTokens is < 0 or > 10_000_000 || report.LatencyMs is < 0 or > 3_600_000)
        {
            throw new InvalidWorkerResultException("Provider, model, prompt version and usage figures are required and bounded.");
        }

        var document = report.Authoring == SourceBundleV2.AuthoringDocument;
        var hasCandidateFiles = document
            ? report.ProfileJson is not null && report.ProfileTsx is null && report.StylesCss is null
            : report.Authoring is null or SourceBundleV2.AuthoringCode &&
                report.ProfileTsx is not null && report.StylesCss is not null && report.ProfileJson is null;
        if ((report.Outcome == GenerationReportOutcome.Candidate) != hasCandidateFiles)
        {
            throw new InvalidWorkerResultException(document
                ? "Exactly candidate document reports carry profile.json."
                : "Exactly candidate code reports carry Profile.tsx and styles.css.");
        }

        var run = await generations.FindRunAsync(runId, cancellationToken) ?? throw new StaleLeaseException("Unknown run.");
        if (run.Steps.SingleOrDefault(s => s.FencingToken == report.FencingToken) is { Outcome: not null } && run.FencingToken == report.FencingToken)
        {
            return GenerationOperations.ToResponse(run);
        }

        var alternatives = NormalizeAlternatives(report.Alternatives, run.Mode);
        var now = clock.GetUtcNow();
        var step = new GenerationStepReport(report.Provider, report.Model, report.PromptVersion, report.InputTokens, report.OutputTokens,
            report.LatencyMs, JsonSerializer.Serialize(diagnostics, BuildOperations.Json));
        switch (report.Outcome)
        {
            case GenerationReportOutcome.ProviderError:
                run.RecordProviderError(report.FencingToken, step, report.Transient, now);
                await SaveOrStaleAsync(run, null, null, cancellationToken);
                break;
            case GenerationReportOutcome.InvalidOutput:
                run.RecordInvalidOutput(report.FencingToken, step, now);
                await SaveOrStaleAsync(run, null, null, cancellationToken);
                break;
            default:
                await RecordCandidateAsync(run, report, step, now, alternatives, cancellationToken);
                break;
        }

        return GenerationOperations.ToResponse(run);
    }

    private async Task RecordCandidateAsync(GenerationRun run, GenerationReport report, GenerationStepReport step, DateTimeOffset now,
        IReadOnlyList<string> alternatives, CancellationToken cancellationToken)
    {
        object source;
        try
        {
            source = report.Authoring == SourceBundleV2.AuthoringDocument
                ? SourceBundleV2.CreateDocument(report.ProfileJson!)
                : SourceBundle.Create(SourceBundle.SchemaVersionV1, SourceBundle.RuntimeVersionV1, SourceBundle.PolicyVersionV1,
                    SourceBundle.EntryPointV1, report.ProfileTsx!, report.StylesCss!);
        }
        catch (RevisionRejectedException rejected)
        {
            // Oversized or malformed text is the model's problem to repair, like any other output error.
            var feedback = JsonSerializer.Serialize(new[]
            {
                new BuildDiagnostic(rejected.Code, "error", rejected.Message, "", "Keep each file within its size limit and use plain text."),
            }, BuildOperations.Json);
            run.RecordInvalidOutput(report.FencingToken, step with { Diagnostics = feedback }, now);
            await SaveOrStaleAsync(run, null, null, cancellationToken);
            return;
        }

        var profile = await profiles.FindAsync(run.ProfileId, cancellationToken)
            ?? throw new InvalidOperationException("A generation run's profile is missing.");
        var parentId = run.CurrentRevisionId ?? run.BaseRevisionId;
        var parent = parentId is { } id ? await revisions.FindAsync(run.ProfileId, id, cancellationToken) : null;
        var origin = run.CurrentRevisionId is not null ? RevisionOrigin.Repair : RevisionOrigin.Ai;
        var revision = source switch
        {
            SourceBundleV2 v2 => ProfileRevision.Create(Guid.NewGuid(), profile, parent, origin, run.OwnerId, now, v2),
            SourceBundle v1 => ProfileRevision.Create(Guid.NewGuid(), profile, parent, origin, run.OwnerId, now, v1),
            _ => throw new InvalidOperationException("Unsupported generation source."),
        };
        var build = BuildJob.Schedule(Guid.NewGuid(), revision, run.OwnerId,
            BuildOperations.DataSnapshot(profile, revision.SchemaVersion), now,
            contentVersion: profile.ContentVersion);
        run.RecordCandidate(report.FencingToken, step, revision, build, now, alternatives);
        await SaveOrStaleAsync(run, revision, build, cancellationToken);
    }

    private static List<string> NormalizeAlternatives(IReadOnlyList<string>? alternatives, string mode)
    {
        if (alternatives is null || alternatives.Count == 0) return [];
        if (mode != "ranked")
        {
            throw new InvalidWorkerResultException("Only ranked runs may report alternative candidates.");
        }

        if (alternatives.Count > 3)
        {
            throw new InvalidWorkerResultException("At most 3 alternative candidates are accepted.");
        }

        var normalized = new List<string>(alternatives.Count);
        foreach (var alternative in alternatives)
        {
            if (string.IsNullOrWhiteSpace(alternative) || !CanonicalJson.IsWellFormed(alternative) ||
                Encoding.UTF8.GetByteCount(alternative) > 32_768)
            {
                throw new InvalidWorkerResultException("An alternative candidate is malformed or exceeds its size limit.");
            }

            normalized.Add(alternative);
        }

        return normalized;
    }

    private async Task SaveOrStaleAsync(GenerationRun run, ProfileRevision? revision, BuildJob? build, CancellationToken cancellationToken)
    {
        try
        {
            await generations.SaveAsync(run, revision, build, cancellationToken);
        }
        catch (ConcurrentUpdateException exception)
        {
            throw new StaleLeaseException("The run changed concurrently: " + exception.Message);
        }
    }

    private static bool Label(string? value) =>
        value is { Length: > 0 and <= 100 } && value.All(c => c is >= ' ' and <= '~');
}
