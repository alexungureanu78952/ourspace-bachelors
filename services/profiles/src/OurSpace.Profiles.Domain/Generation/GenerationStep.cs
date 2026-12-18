namespace OurSpace.Profiles.Domain;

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
