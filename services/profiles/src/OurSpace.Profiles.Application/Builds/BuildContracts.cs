namespace OurSpace.Profiles.Application;

public sealed record BuildDiagnostic(string Code, string Severity, string Message, string Path, string? Recommendation);

public sealed record BuildAttemptSummary(int AttemptNumber, string? Outcome, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt);

public sealed record BuildJobResponse(
    Guid Id, Guid ProfileId, Guid RevisionId, string Status, int AttemptCount, int MaxAttempts, bool CancellationRequested,
    Guid? ArtifactId, IReadOnlyList<BuildDiagnostic> Diagnostics, IReadOnlyList<BuildAttemptSummary> Attempts,
    DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);

public sealed record PreviewSessionResponse(string Token, DateTimeOffset ExpiresAt);

/// <summary>A preview capability, or the render job that must finish before one can be issued.</summary>
public sealed record PreviewSessionResult(PreviewSessionResponse? Session, BuildJobResponse? RenderJob);

public sealed record PreviewContent(string Html, IReadOnlyDictionary<string, string> Headers);

/// <summary>The owner's latest successfully built page, reachable through a short-lived preview capability.</summary>
public sealed record CurrentPageResponse(Guid ArtifactId, Guid RevisionId, DateTimeOffset BuiltAt, string Token, DateTimeOffset ExpiresAt);
