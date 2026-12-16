namespace OurSpace.Profiles.Domain;

public enum BuildJobStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
    Rejected,
    Cancelled,
}

public enum BuildOutcome
{
    Succeeded,
    Rejected,
    Failed,
}

/// <summary>A worker result that does not match the job's current lease (stale, lost or terminal). Maps to HTTP 409.</summary>
public sealed class StaleLeaseException(string message) : Exception(message);

/// <summary>
/// Build/validation job for one revision, following the state machine in docs/DOMAIN_AND_API_CONTRACTS.md:
/// queued -> running -> succeeded | failed | rejected | cancelled. Terminal states never return to running.
/// Every claim increments <see cref="FencingToken"/>; only the current token may heartbeat or complete.
/// </summary>
public sealed class BuildJob
{
    public const int DefaultMaxAttempts = 3;
    private readonly List<BuildAttempt> attempts = [];

    private BuildJob() { }

    public Guid Id { get; private set; }
    public Guid ProfileId { get; private set; }
    public Guid RevisionId { get; private set; }

    /// <summary>Recorded so a later account suspension can find and cancel the owner's work (ADR-013).</summary>
    public Guid OwnerId { get; private set; }

    public BuildJobStatus Status { get; private set; }
    public string RuntimeVersion { get; private set; } = string.Empty;
    public string PolicyVersion { get; private set; } = string.Empty;

    /// <summary>profile-data-v1 JSON captured when the job was scheduled; the artifact embeds exactly this data.</summary>
    public string DataSnapshot { get; private set; } = string.Empty;

    /// <summary>The profile content version captured together with the snapshot; publication rejects stale artifacts.</summary>
    public int ContentVersion { get; private set; }

    public int AttemptCount { get; private set; }
    public int MaxAttempts { get; private set; }
    public long FencingToken { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }
    public bool CancellationRequested { get; private set; }
    public Guid? ArtifactId { get; private set; }

    /// <summary>
    /// When set, this job re-renders an old publication whose HTML was trimmed by retention. A successful build
    /// materializes the rendition on that artifact instead of creating a new history entry.
    /// </summary>
    public Guid? ReplayArtifactId { get; private set; }

    /// <summary>JSON array of diagnostics from the terminal attempt; empty array otherwise.</summary>
    public string Diagnostics { get; private set; } = "[]";

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>Optimistic concurrency token (PostgreSQL xmin).</summary>
    public uint Version { get; private set; }

    public IReadOnlyList<BuildAttempt> Attempts => attempts;

    public bool IsTerminal => Status is not (BuildJobStatus.Queued or BuildJobStatus.Running);

    public static BuildJob Schedule(Guid id, ProfileRevision revision, Guid ownerId, string dataSnapshot, DateTimeOffset now,
        int maxAttempts = DefaultMaxAttempts, int contentVersion = 0)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSnapshot);
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(ownerId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);
        return new BuildJob
        {
            Id = id,
            ProfileId = revision.ProfileId,
            RevisionId = revision.Id,
            OwnerId = ownerId,
            Status = BuildJobStatus.Queued,
            RuntimeVersion = revision.RuntimeVersion,
            PolicyVersion = revision.PolicyVersion,
            DataSnapshot = dataSnapshot,
            ContentVersion = contentVersion,
            MaxAttempts = maxAttempts,
            CreatedAt = Truncate(now),
        };
    }

    /// <summary>Schedules a job that re-renders one cold artifact from its saved revision and data snapshot.</summary>
    public static BuildJob ScheduleReplay(
        Guid id, ProfileRevision revision, Guid ownerId, string dataSnapshot, DateTimeOffset now,
        int contentVersion, Guid replayArtifactId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(replayArtifactId, Guid.Empty);
        var job = Schedule(id, revision, ownerId, dataSnapshot, now, contentVersion: contentVersion);
        job.ReplayArtifactId = replayArtifactId;
        return job;
    }

    /// <summary>True when a worker may claim this job now. Expired running leases count as claimable while attempts remain.</summary>
    public bool IsClaimable(DateTimeOffset now) =>
        !CancellationRequested && (Status == BuildJobStatus.Queued ||
            (Status == BuildJobStatus.Running && LeaseExpiresAt <= now && AttemptCount < MaxAttempts));


    public BuildAttempt Claim(Guid attemptId, string workerId, DateTimeOffset now, TimeSpan lease)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workerId);
        if (!IsClaimable(now)) throw new InvalidOperationException("The job is not claimable.");
        if (Status == BuildJobStatus.Running)
        {
            // The previous holder lost its lease; its attempt is closed as abandoned before the new claim.
            CurrentAttempt()?.Finish("abandoned", "[]", now);
        }

        Status = BuildJobStatus.Running;
        AttemptCount++;
        FencingToken++;
        LeaseExpiresAt = Truncate(now + lease);
        var attempt = BuildAttempt.Start(attemptId, Id, AttemptCount, FencingToken, workerId, Truncate(now));
        attempts.Add(attempt);
        return attempt;
    }

    public void Heartbeat(long fencingToken, DateTimeOffset now, TimeSpan lease)
    {
        RequireLease(fencingToken, now);
        LeaseExpiresAt = Truncate(now + lease);
    }

    /// <summary>
    /// Records the current attempt's result. A transient failure re-queues the job while attempts remain.
    /// A cancellation requested while running wins over any result: no artifact is accepted.
    /// </summary>
    public void Complete(long fencingToken, BuildOutcome outcome, bool transient, string diagnostics, Guid? artifactId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(diagnostics);
        RequireLease(fencingToken, now);
        var attempt = CurrentAttempt()!;
        if (CancellationRequested)
        {
            // Whatever the worker produced is discarded, including a successful artifact.
            attempt.Finish("cancelled", diagnostics, now);
            Finish(BuildJobStatus.Cancelled, "[]", null, now);
            return;
        }

        if (outcome == BuildOutcome.Succeeded != artifactId.HasValue)
        {
            throw new ArgumentException("Exactly the succeeded outcome carries an artifact.", nameof(artifactId));
        }

        attempt.Finish(outcome.ToString().ToLowerInvariant(), diagnostics, now);
        switch (outcome)
        {
            case BuildOutcome.Succeeded:
                Finish(BuildJobStatus.Succeeded, "[]", artifactId, now);
                break;
            case BuildOutcome.Rejected:
                // Invalid source is a terminal result; retries never apply to it.
                Finish(BuildJobStatus.Rejected, diagnostics, null, now);
                break;
            case BuildOutcome.Failed when transient && AttemptCount < MaxAttempts:
                Status = BuildJobStatus.Queued;
                LeaseExpiresAt = null;
                break;
            case BuildOutcome.Failed:
                Finish(BuildJobStatus.Failed, diagnostics, null, now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(outcome));
        }
    }

    /// <summary>Idempotent. Queued jobs cancel immediately; running jobs record the request and stop at the next heartbeat or completion.</summary>
    public void RequestCancellation(DateTimeOffset now)
    {
        if (IsTerminal) return;
        CancellationRequested = true;
        if (Status == BuildJobStatus.Queued) Finish(BuildJobStatus.Cancelled, "[]", null, now);
    }

    /// <summary>
    /// Settles a running job whose lease expired and that cannot be claimed again: a pending cancellation becomes
    /// cancelled, an exhausted attempt budget becomes failed. Returns true when the job became terminal.
    /// </summary>
    public bool ResolveExpiredLease(DateTimeOffset now)
    {
        if (Status != BuildJobStatus.Running || LeaseExpiresAt > now) return false;
        if (CancellationRequested)
        {
            CurrentAttempt()?.Finish("abandoned", "[]", now);
            Finish(BuildJobStatus.Cancelled, "[]", null, now);
            return true;
        }

        if (AttemptCount < MaxAttempts) return false;
        CurrentAttempt()?.Finish("abandoned", "[]", now);
        Finish(BuildJobStatus.Failed, """[{"code":"BUILD_LEASE_EXHAUSTED","severity":"error","message":"The build did not finish within its attempt budget.","path":"","recommendation":"Retry the build; if it keeps failing, report it."}]""", null, now);
        return true;
    }

    private BuildAttempt? CurrentAttempt() => attempts.Count == 0 ? null : attempts.MaxBy(a => a.AttemptNumber);

    private void RequireLease(long fencingToken, DateTimeOffset now)
    {
        if (Status != BuildJobStatus.Running || fencingToken != FencingToken || LeaseExpiresAt <= now)
        {
            throw new StaleLeaseException("The lease is no longer held by this worker.");
        }
    }

    private void Finish(BuildJobStatus status, string diagnostics, Guid? artifactId, DateTimeOffset now)
    {
        Status = status;
        Diagnostics = diagnostics;
        ArtifactId = artifactId;
        LeaseExpiresAt = null;
        CompletedAt = Truncate(now);
    }

    internal static DateTimeOffset Truncate(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - (utc.Ticks % 10), TimeSpan.Zero);
    }
}

public sealed class BuildAttempt
{
    private BuildAttempt() { }

    public Guid Id { get; private set; }
    public Guid JobId { get; private set; }
    public int AttemptNumber { get; private set; }
    public long FencingToken { get; private set; }
    public string WorkerId { get; private set; } = string.Empty;
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>null while running; then succeeded, rejected, failed, cancelled or abandoned.</summary>
    public string? Outcome { get; private set; }

    public string Diagnostics { get; private set; } = "[]";

    internal static BuildAttempt Start(Guid id, Guid jobId, int number, long fencingToken, string workerId, DateTimeOffset now) =>
        new() { Id = id, JobId = jobId, AttemptNumber = number, FencingToken = fencingToken, WorkerId = workerId, StartedAt = now };

    internal void Finish(string outcome, string diagnostics, DateTimeOffset now)
    {
        if (Outcome is not null) return;
        Outcome = outcome;
        Diagnostics = diagnostics;
        FinishedAt = BuildJob.Truncate(now);
    }
}
