using System.Text.Json;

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

/// <summary>
/// One bounded AI generation: an initial model call followed by repairs driven by validator diagnostics, until a
/// candidate builds successfully or the budget is spent. Every candidate becomes an immutable revision (origin ai
/// or repair) validated by the same build pipeline as manual edits (ADR-003, ADR-005).
/// </summary>
public sealed class GenerationRun
{
    public const int DefaultMaxModelCalls = 3;
    public const int DefaultMaxTokens = 60_000;
    public const int MaxProviderRetries = 3;
    public const int MaxPromptLength = 2_000;
    public static readonly string[] Modes = ["document", "plan", "theme", "ranked", "repair"];
    public const int MaxTemplateIdLength = 40;
    private readonly List<GenerationStep> steps = [];

    private GenerationRun() { }

    public Guid Id { get; private set; }
    public Guid ProfileId { get; private set; }

    /// <summary>Recorded so a later account suspension can find and cancel the owner's work (ADR-013).</summary>
    public Guid OwnerId { get; private set; }

    /// <summary>The creator's description. Excluded from logs (MVP_SPECIFICATION.md).</summary>
    public string Prompt { get; private set; } = string.Empty;

    /// <summary>document, plan, theme, ranked or repair. Stored rather than inferred so prompts stay reproducible.</summary>
    public string Mode { get; private set; } = "document";

    /// <summary>The template selected by the creator for theme mode, if any.</summary>
    public string? TemplateId { get; private set; }

    /// <summary>Optional revision the model starts from ("change my current layout").</summary>
    public Guid? BaseRevisionId { get; private set; }

    public GenerationRunStatus Status { get; private set; }
    public int MaxModelCalls { get; private set; }
    public int ModelCalls { get; private set; }
    public int ProviderRetries { get; private set; }
    public int MaxTokens { get; private set; }
    public int TokensUsed { get; private set; }
    public long FencingToken { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }
    public bool CancellationRequested { get; private set; }

    /// <summary>The latest candidate revision; the parent of the next repair.</summary>
    public Guid? CurrentRevisionId { get; private set; }

    public Guid? CurrentBuildJobId { get; private set; }
    public Guid? ResultArtifactId { get; private set; }

    /// <summary>JSON diagnostics the next repair must address (validator or output-format problems).</summary>
    public string Feedback { get; private set; } = "[]";

    /// <summary>The alternative candidate documents from ranked mode, best first. Empty for other modes.</summary>
    public string Alternatives { get; private set; } = "[]";

    /// <summary>JSON diagnostics explaining a terminal failure.</summary>
    public string Diagnostics { get; private set; } = "[]";

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public uint Version { get; private set; }
    public IReadOnlyList<GenerationStep> Steps => steps;

    public bool IsTerminal => Status is GenerationRunStatus.Succeeded or GenerationRunStatus.Failed or
        GenerationRunStatus.Exhausted or GenerationRunStatus.Cancelled;

    /// <summary>The next model call is a repair when a candidate or feedback already exists.</summary>
    public bool NextCallIsRepair => CurrentRevisionId is not null || Feedback != "[]";

    public static GenerationRun Start(Guid id, Profile profile, Guid ownerId, string prompt, ProfileRevision? baseRevision, DateTimeOffset now,
        int maxModelCalls = DefaultMaxModelCalls, int maxTokens = DefaultMaxTokens,
        string mode = "document", string? templateId = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxModelCalls, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTokens, 1);
        var normalized = prompt.Trim();
        if (normalized.Length is 0 or > MaxPromptLength || !CanonicalJson.IsWellFormed(normalized) ||
            normalized.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
        {
            throw new GenerationRejectedException("GENERATION_PROMPT", $"Describe the layout in 1-{MaxPromptLength} characters of plain text.");
        }

        var normalizedMode = mode.Trim().ToLowerInvariant();
        if (!Modes.Contains(normalizedMode, StringComparer.Ordinal))
        {
            throw new GenerationRejectedException(
                "GENERATION_MODE", "mode must be document, plan, theme, ranked or repair.");
        }

        if (normalizedMode == "theme" && !IsTemplateId(templateId))
        {
            throw new GenerationRejectedException(
                "GENERATION_TEMPLATE", "Theme mode needs one template id from the catalog.");
        }

        if (normalizedMode != "theme") templateId = null;
        if (normalizedMode == "repair" && baseRevision is null)
        {
            throw new GenerationRejectedException(
                "GENERATION_BASE_REVISION", "Repair mode needs the revision of the current page.");
        }

        if (baseRevision is not null && baseRevision.ProfileId != profile.Id)
        {
            throw new GenerationRejectedException("GENERATION_BASE_REVISION", "baseRevisionId must reference a revision of the same profile.");
        }

        return new GenerationRun
        {
            Id = id,
            ProfileId = profile.Id,
            OwnerId = ownerId,
            Prompt = normalized,
            Mode = normalizedMode,
            TemplateId = templateId,
            BaseRevisionId = baseRevision?.Id,
            Status = GenerationRunStatus.Queued,
            MaxModelCalls = maxModelCalls,
            MaxTokens = maxTokens,
            CreatedAt = BuildJob.Truncate(now),
        };
    }

    public bool IsClaimable(DateTimeOffset now) =>
        !CancellationRequested && (Status == GenerationRunStatus.Queued ||
            (Status == GenerationRunStatus.Generating && LeaseExpiresAt <= now && ModelCalls < MaxModelCalls));

    /// <summary>
    /// Claims the next model call. The call counts against the budget immediately, so a worker that crashes after
    /// spending tokens still consumes an attempt.
    /// </summary>
    public GenerationStep Claim(Guid stepId, string workerId, DateTimeOffset now, TimeSpan lease)
    {
        if (!IsClaimable(now)) throw new InvalidOperationException("The run is not claimable.");
        if (Status == GenerationRunStatus.Generating) CurrentStep()?.Abandon(now);
        Status = GenerationRunStatus.Generating;
        ModelCalls++;
        FencingToken++;
        LeaseExpiresAt = BuildJob.Truncate(now + lease);
        var step = GenerationStep.Start(stepId, Id, steps.Count + 1, NextCallIsRepair ? "repair" : "generate", FencingToken, workerId, now);
        steps.Add(step);
        return step;
    }

    public void Heartbeat(long fencingToken, DateTimeOffset now, TimeSpan lease)
    {
        RequireLease(fencingToken, now);
        LeaseExpiresAt = BuildJob.Truncate(now + lease);
    }

    /// <summary>Records a usable candidate; the caller has created its revision and build job.</summary>
    public void RecordCandidate(
        long fencingToken, GenerationStepReport report, ProfileRevision revision, BuildJob build,
        DateTimeOffset now, IReadOnlyList<string>? alternatives = null)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(build);
        if (alternatives is { Count: > 3 }) throw new ArgumentOutOfRangeException(nameof(alternatives));
        var step = BeginReport(fencingToken, report, now);
        step.Finish(GenerationStepOutcome.Candidate, report, revision.Id, build.Id, now);
        Alternatives = JsonSerializer.Serialize(alternatives ?? []);
        if (CancellationRequested)
        {
            build.RequestCancellation(now);
            Finish(GenerationRunStatus.Cancelled, "[]", now);
            return;
        }

        CurrentRevisionId = revision.Id;
        CurrentBuildJobId = build.Id;
        Feedback = "[]";
        Status = GenerationRunStatus.Building;
        LeaseExpiresAt = null;
    }

    /// <summary>The reply was unusable; its problems become feedback for a repair while budget remains.</summary>
    public void RecordInvalidOutput(long fencingToken, GenerationStepReport report, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(report);
        var step = BeginReport(fencingToken, report, now);
        step.Finish(GenerationStepOutcome.InvalidOutput, report, null, null, now);
        RequeueOrExhaust(report.Diagnostics, now);
    }

    /// <summary>
    /// The provider call failed. Transient failures (rate limits, timeouts, 5xx) are retried a bounded number of
    /// times without consuming the repair budget; anything else fails the run.
    /// </summary>
    public void RecordProviderError(long fencingToken, GenerationStepReport report, bool transient, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(report);
        var step = BeginReport(fencingToken, report, now);
        step.Finish(GenerationStepOutcome.ProviderError, report, null, null, now);
        if (CancellationRequested)
        {
            Finish(GenerationRunStatus.Cancelled, "[]", now);
        }
        else if (transient && ProviderRetries < MaxProviderRetries)
        {
            ProviderRetries++;
            ModelCalls--;
            Status = GenerationRunStatus.Queued;
            LeaseExpiresAt = null;
        }
        else
        {
            Finish(GenerationRunStatus.Failed, report.Diagnostics, now);
        }
    }

    /// <summary>Advances the run when its current build job reaches a terminal state. Other jobs are ignored.</summary>
    public void OnBuildFinished(BuildJob job, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (Status != GenerationRunStatus.Building || job.Id != CurrentBuildJobId || !job.IsTerminal) return;
        CurrentStep()?.RecordBuild(job.Status);
        if (CancellationRequested || job.Status == BuildJobStatus.Cancelled)
        {
            Finish(GenerationRunStatus.Cancelled, "[]", now);
        }
        else if (job.Status == BuildJobStatus.Succeeded)
        {
            ResultArtifactId = job.ArtifactId;
            Finish(GenerationRunStatus.Succeeded, "[]", now);
        }
        else if (job.Status == BuildJobStatus.Rejected || (job.Status == BuildJobStatus.Failed && job.Diagnostics.Contains("BUILD_RESOURCE_LIMIT", StringComparison.Ordinal)))
        {
            // Validator findings (and over-complex output) are what repairs are for.
            RequeueOrExhaust(job.Diagnostics, now);
        }
        else
        {
            Finish(GenerationRunStatus.Failed, job.Diagnostics, now);
        }
    }

    /// <summary>Idempotent. Queued runs cancel immediately; otherwise the next report or build result settles it.</summary>
    public void RequestCancellation(DateTimeOffset now)
    {
        if (IsTerminal) return;
        CancellationRequested = true;
        if (Status == GenerationRunStatus.Queued) Finish(GenerationRunStatus.Cancelled, "[]", now);
    }

    /// <summary>Settles a run whose generation lease expired and that cannot be claimed again.</summary>
    public bool ResolveExpiredLease(DateTimeOffset now)
    {
        if (Status != GenerationRunStatus.Generating || LeaseExpiresAt > now) return false;
        if (CancellationRequested)
        {
            CurrentStep()?.Abandon(now);
            Finish(GenerationRunStatus.Cancelled, "[]", now);
            return true;
        }

        if (ModelCalls < MaxModelCalls) return false;
        CurrentStep()?.Abandon(now);
        Finish(GenerationRunStatus.Exhausted, Exhausted("The model did not answer within the attempt budget."), now);
        return true;
    }

    private void RequeueOrExhaust(string feedback, DateTimeOffset now)
    {
        if (CancellationRequested)
        {
            Finish(GenerationRunStatus.Cancelled, "[]", now);
        }
        else if (ModelCalls >= MaxModelCalls || TokensUsed >= MaxTokens)
        {
            // The last problems stay visible to the creator, who can fix them manually.
            Finish(GenerationRunStatus.Exhausted, feedback, now);
        }
        else
        {
            Feedback = feedback;
            Status = GenerationRunStatus.Queued;
            LeaseExpiresAt = null;
            CurrentBuildJobId = null;
        }
    }

    private GenerationStep BeginReport(long fencingToken, GenerationStepReport report, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(report);
        RequireLease(fencingToken, now);
        if (report.InputTokens < 0 || report.OutputTokens < 0) throw new ArgumentOutOfRangeException(nameof(report));
        TokensUsed = (int)Math.Min(int.MaxValue, (long)TokensUsed + report.InputTokens + report.OutputTokens);
        return CurrentStep()!;
    }

    private GenerationStep? CurrentStep() => steps.Count == 0 ? null : steps.MaxBy(s => s.Number);

    private void RequireLease(long fencingToken, DateTimeOffset now)
    {
        if (Status != GenerationRunStatus.Generating || fencingToken != FencingToken || LeaseExpiresAt <= now)
        {
            throw new StaleLeaseException("The generation lease is no longer held by this worker.");
        }
    }

    private static bool IsTemplateId(string? value)
    {
        if (value is not { Length: >= 1 and <= MaxTemplateIdLength } ||
            !value.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
        {
            return false;
        }

        return value[0] is not '-' && value[^1] is not '-';
    }

    private void Finish(GenerationRunStatus status, string diagnostics, DateTimeOffset now)
    {
        Status = status;
        Diagnostics = diagnostics;
        LeaseExpiresAt = null;
        CompletedAt = BuildJob.Truncate(now);
    }

    private static string Exhausted(string message) =>
        $$"""[{"code":"GENERATION_BUDGET_EXHAUSTED","severity":"error","message":"{{message}}","path":"","recommendation":"Edit the layout manually or try a simpler description."}]""";
}

public sealed class GenerationStep
{
    private GenerationStep() { }

    public Guid Id { get; private set; }
    public Guid RunId { get; private set; }
    public int Number { get; private set; }

    /// <summary>generate or repair.</summary>
    public string Kind { get; private set; } = string.Empty;

    public long FencingToken { get; private set; }
    public string WorkerId { get; private set; } = string.Empty;
    public string? Outcome { get; private set; }
    public string? Provider { get; private set; }
    public string? Model { get; private set; }
    public string? PromptVersion { get; private set; }
    public int InputTokens { get; private set; }
    public int OutputTokens { get; private set; }
    public int LatencyMs { get; private set; }
    public Guid? RevisionId { get; private set; }
    public Guid? BuildJobId { get; private set; }

    /// <summary>Terminal status of the candidate's build, once known.</summary>
    public string? BuildOutcome { get; private set; }

    public string Diagnostics { get; private set; } = "[]";
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    internal static GenerationStep Start(Guid id, Guid runId, int number, string kind, long fencingToken, string workerId, DateTimeOffset now) =>
        new() { Id = id, RunId = runId, Number = number, Kind = kind, FencingToken = fencingToken, WorkerId = workerId, StartedAt = BuildJob.Truncate(now) };

    internal void Finish(GenerationStepOutcome outcome, GenerationStepReport report, Guid? revisionId, Guid? buildJobId, DateTimeOffset now)
    {
        Outcome = outcome switch
        {
            GenerationStepOutcome.Candidate => "candidate",
            GenerationStepOutcome.InvalidOutput => "invalid_output",
            _ => "provider_error",
        };
        Provider = report.Provider;
        Model = report.Model;
        PromptVersion = report.PromptVersion;
        InputTokens = report.InputTokens;
        OutputTokens = report.OutputTokens;
        LatencyMs = report.LatencyMs;
        Diagnostics = report.Diagnostics;
        RevisionId = revisionId;
        BuildJobId = buildJobId;
        FinishedAt = BuildJob.Truncate(now);
    }

    internal void Abandon(DateTimeOffset now)
    {
        if (Outcome is not null) return;
        Outcome = "abandoned";
        FinishedAt = BuildJob.Truncate(now);
    }

    internal void RecordBuild(BuildJobStatus status) => BuildOutcome = status.ToString().ToLowerInvariant();
}

/// <summary>A generation request the rules do not accept (HTTP 422).</summary>
public sealed class GenerationRejectedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
