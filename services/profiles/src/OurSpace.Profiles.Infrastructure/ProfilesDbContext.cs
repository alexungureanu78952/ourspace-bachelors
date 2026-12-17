using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Infrastructure;

public sealed class ProfilesDbContext(DbContextOptions<ProfilesDbContext> options) : DbContext(options)
{
    public DbSet<Profile> Profiles => Set<Profile>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<ProfileRevision> Revisions => Set<ProfileRevision>();
    public DbSet<BuildJob> BuildJobs => Set<BuildJob>();
    public DbSet<ProfileArtifact> Artifacts => Set<ProfileArtifact>();
    public DbSet<PreviewSession> PreviewSessions => Set<PreviewSession>();
    public DbSet<GenerationRun> GenerationRuns => Set<GenerationRun>();
    public DbSet<ProfilePublication> Publications => Set<ProfilePublication>();
    public DbSet<PublicationAudit> PublicationAudits => Set<PublicationAudit>();
    public DbSet<PublicationValidation> PublicationValidations => Set<PublicationValidation>();
    public DbSet<ModerationReview> ModerationReviews => Set<ModerationReview>();
    public DbSet<ArtifactRevocation> ArtifactRevocations => Set<ArtifactRevocation>();
    public DbSet<ProfileHandleAlias> HandleAliases => Set<ProfileHandleAlias>();
    public DbSet<AvatarJob> AvatarJobs => Set<AvatarJob>();
    public DbSet<ProfileAsset> ProfileAssets => Set<ProfileAsset>();
    public DbSet<AccountStatusProjection> AccountStatusProjections => Set<AccountStatusProjection>();
    public DbSet<AccountLifecycleInboxMessage> AccountLifecycleInboxMessages => Set<AccountLifecycleInboxMessage>();

    /// <summary>
    /// A build job can become terminal through worker completion, creator cancellation or lease expiry. Whichever
    /// path saves it, the generation run waiting on that job advances in the same transaction.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var finished = ChangeTracker.Entries<BuildJob>()
            .Where(entry => entry.State == EntityState.Modified && entry.Property(j => j.Status).IsModified && entry.Entity.IsTerminal)
            .Select(entry => entry.Entity)
            .ToList();
        foreach (var job in finished)
        {
            var run = await GenerationRuns.Include(r => r.Steps)
                .SingleOrDefaultAsync(r => r.CurrentBuildJobId == job.Id, cancellationToken);
            run?.OnBuildFinished(job, job.CompletedAt ?? DateTimeOffset.UtcNow);
        }

        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var profile = modelBuilder.Entity<Profile>();
        profile.ToTable("Profiles", table =>
        {
            table.HasCheckConstraint("CK_Profiles_DisplayName", "char_length(btrim(\"DisplayName\")) BETWEEN 1 AND 200");
            table.HasCheckConstraint("CK_Profiles_ContentVersion", "\"ContentVersion\" >= 1");
        });
        profile.HasKey(p => p.Id);
        profile.Property(p => p.DisplayName).HasMaxLength(200).IsRequired();
        profile.Property(p => p.Handle).HasMaxLength(30).IsRequired();
        profile.HasIndex(p => p.Handle).IsUnique();
        profile.Property(p => p.Bio).HasMaxLength(2000).IsRequired().HasDefaultValue(string.Empty);
        profile.Property(p => p.Content).HasColumnType("jsonb");
        profile.Property(p => p.ContentVersion).HasDefaultValue(1).IsConcurrencyToken();
        profile.HasIndex(p => p.OwnerId).IsUnique().HasFilter("NOT \"IsArchived\"");

        var alias = modelBuilder.Entity<ProfileHandleAlias>();
        alias.ToTable("ProfileHandleAliases");
        alias.HasKey(a => a.Handle);
        alias.Property(a => a.Handle).HasMaxLength(30);
        alias.HasIndex(a => a.ProfileId);
        alias.HasOne<Profile>().WithMany().HasForeignKey(a => a.ProfileId).OnDelete(DeleteBehavior.Cascade);

        var revision = modelBuilder.Entity<ProfileRevision>();
        revision.ToTable("ProfileRevisions", table =>
        {
            table.HasCheckConstraint("CK_ProfileRevisions_Origin", "\"Origin\" IN ('manual', 'ai', 'repair')");
            table.HasCheckConstraint("CK_ProfileRevisions_RepairParent", "\"Origin\" <> 'repair' OR \"ParentRevisionId\" IS NOT NULL");
            table.HasCheckConstraint("CK_ProfileRevisions_SourceDigest", "\"SourceDigest\" ~ '^[0-9a-f]{64}$'");
        });
        revision.HasKey(r => r.Id);
        revision.Property(r => r.Sequence).UseIdentityAlwaysColumn().ValueGeneratedOnAdd();
        revision.HasIndex(r => r.Sequence).IsUnique();
        revision.HasIndex(r => new { r.ProfileId, r.Sequence }).IsDescending(false, true);
        revision.Property(r => r.Origin).HasConversion(
            origin => origin.ToString().ToLowerInvariant(),
            value => Enum.Parse<RevisionOrigin>(value, true)).HasMaxLength(16);
        revision.Property(r => r.SchemaVersion).HasMaxLength(64);
        revision.Property(r => r.RuntimeVersion).HasMaxLength(64);
        revision.Property(r => r.PolicyVersion).HasMaxLength(64);
        revision.Property(r => r.EntryPoint).HasMaxLength(64);
        revision.Property(r => r.Authoring).HasMaxLength(16).HasDefaultValue(SourceBundleV2.AuthoringCode);
        revision.Property(r => r.DocumentJson).HasColumnType("text");
        revision.Property(r => r.SourceDigest).HasMaxLength(64).IsFixedLength();
        revision.HasOne<Profile>().WithMany().HasForeignKey(r => r.ProfileId).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<ProfileRevision>().WithMany().HasForeignKey(r => r.ParentRevisionId).OnDelete(DeleteBehavior.Restrict);

        var job = modelBuilder.Entity<BuildJob>();
        job.ToTable("BuildJobs", table =>
        {
            table.HasCheckConstraint("CK_BuildJobs_Status", "\"Status\" IN ('queued', 'running', 'succeeded', 'failed', 'rejected', 'cancelled')");
            table.HasCheckConstraint("CK_BuildJobs_Attempts", "\"AttemptCount\" BETWEEN 0 AND \"MaxAttempts\"");
            table.HasCheckConstraint("CK_BuildJobs_Lease", "(\"Status\" = 'running') = (\"LeaseExpiresAt\" IS NOT NULL)");
            table.HasCheckConstraint("CK_BuildJobs_Artifact", "(\"Status\" = 'succeeded') = (\"ArtifactId\" IS NOT NULL)");
        });
        job.HasKey(j => j.Id);
        job.Property(j => j.Id).ValueGeneratedNever();
        job.Property(j => j.Status).HasConversion(
            status => status.ToString().ToLowerInvariant(),
            value => Enum.Parse<BuildJobStatus>(value, true)).HasMaxLength(16);
        job.Property(j => j.RuntimeVersion).HasMaxLength(64);
        job.Property(j => j.PolicyVersion).HasMaxLength(64);
        job.Property(j => j.DataSnapshot).HasColumnType("jsonb");
        job.Property(j => j.Diagnostics).HasColumnType("jsonb");
        job.Property(j => j.Version).IsRowVersion();
        job.Ignore(j => j.IsTerminal);
        job.HasIndex(j => new { j.Status, j.CreatedAt });
        job.HasIndex(j => j.OwnerId);
        job.HasIndex(j => j.ReplayArtifactId);
        job.HasOne<ProfileRevision>().WithMany().HasForeignKey(j => j.RevisionId).OnDelete(DeleteBehavior.Restrict);
        job.HasMany(j => j.Attempts).WithOne().HasForeignKey(a => a.JobId).OnDelete(DeleteBehavior.Cascade);
        job.Navigation(j => j.Attempts).UsePropertyAccessMode(PropertyAccessMode.Field);

        var attempt = modelBuilder.Entity<BuildAttempt>();
        attempt.ToTable("BuildAttempts");
        attempt.HasKey(a => a.Id);
        attempt.Property(a => a.Id).ValueGeneratedNever();
        attempt.Property(a => a.WorkerId).HasMaxLength(100);
        attempt.Property(a => a.Outcome).HasMaxLength(16);
        attempt.Property(a => a.Diagnostics).HasColumnType("jsonb");
        attempt.HasIndex(a => new { a.JobId, a.AttemptNumber }).IsUnique();

        var artifact = modelBuilder.Entity<ProfileArtifact>();
        artifact.ToTable("ProfileArtifacts");
        artifact.HasKey(a => a.Id);
        artifact.Property(a => a.Id).ValueGeneratedNever();
        foreach (var name in new[] { nameof(ProfileArtifact.SourceDigest), nameof(ProfileArtifact.RuntimeDigest), nameof(ProfileArtifact.HtmlDigest), nameof(ProfileArtifact.HeadersDigest) })
        {
            artifact.Property<string>(name).HasMaxLength(64).IsFixedLength();
        }

        artifact.Property(a => a.ArtifactFormatVersion).HasMaxLength(64);
        artifact.Property(a => a.RuntimeVersion).HasMaxLength(64);
        artifact.Property(a => a.PolicyVersion).HasMaxLength(64);
        artifact.Property(a => a.Headers).HasColumnType("jsonb");
        artifact.Property(a => a.Metadata).HasColumnType("jsonb");
        artifact.HasIndex(a => a.BuildAttemptId).IsUnique();
        artifact.HasIndex(a => a.RevisionId);
        artifact.HasIndex(a => new { a.ProfileId, a.CreatedAt });
        artifact.HasIndex(a => a.AvatarAssetId);
        artifact.HasIndex(a => a.PurgedAt);
        artifact.HasOne<ProfileAsset>().WithMany().HasForeignKey(a => a.AvatarAssetId)
            .OnDelete(DeleteBehavior.SetNull);
        artifact.HasOne<ProfileRevision>().WithMany().HasForeignKey(a => a.RevisionId).OnDelete(DeleteBehavior.Restrict);
        artifact.HasOne<BuildAttempt>().WithMany().HasForeignKey(a => a.BuildAttemptId).OnDelete(DeleteBehavior.Restrict);

        var preview = modelBuilder.Entity<PreviewSession>();
        preview.ToTable("PreviewSessions");
        preview.HasKey(p => p.Id);
        preview.Property(p => p.Id).ValueGeneratedNever();
        preview.Property(p => p.TokenHash).HasMaxLength(64).IsFixedLength();
        preview.HasIndex(p => p.TokenHash).IsUnique();
        preview.HasIndex(p => p.ExpiresAt);
        preview.HasOne<ProfileArtifact>().WithMany().HasForeignKey(p => p.ArtifactId).OnDelete(DeleteBehavior.Cascade);

        var run = modelBuilder.Entity<GenerationRun>();
        run.ToTable("GenerationRuns", table =>
        {
            table.HasCheckConstraint("CK_GenerationRuns_Status", "\"Status\" IN ('queued', 'generating', 'building', 'succeeded', 'failed', 'exhausted', 'cancelled')");
            table.HasCheckConstraint("CK_GenerationRuns_Budget", "\"ModelCalls\" BETWEEN 0 AND \"MaxModelCalls\" AND \"TokensUsed\" >= 0");
            table.HasCheckConstraint("CK_GenerationRuns_Lease", "(\"Status\" = 'generating') = (\"LeaseExpiresAt\" IS NOT NULL)");
            table.HasCheckConstraint("CK_GenerationRuns_Result", "(\"Status\" = 'succeeded') = (\"ResultArtifactId\" IS NOT NULL)");
            table.HasCheckConstraint("CK_GenerationRuns_Mode", "\"Mode\" IN ('document', 'plan', 'theme', 'ranked', 'repair')");
            table.HasCheckConstraint("CK_GenerationRuns_Template", "(\"Mode\" = 'theme') = (\"TemplateId\" IS NOT NULL)");
        });
        run.HasKey(r => r.Id);
        run.Property(r => r.Id).ValueGeneratedNever();
        run.Property(r => r.Status).HasConversion(
            status => status.ToString().ToLowerInvariant(),
            value => Enum.Parse<GenerationRunStatus>(value, true)).HasMaxLength(16);
        run.Property(r => r.Prompt).HasMaxLength(GenerationRun.MaxPromptLength);
        run.Property(r => r.Mode).HasMaxLength(16).HasDefaultValue("document");
        run.Property(r => r.TemplateId).HasMaxLength(GenerationRun.MaxTemplateIdLength);
        run.Property(r => r.Prompt).HasMaxLength(GenerationRun.MaxPromptLength);
        run.Property(r => r.Feedback).HasColumnType("jsonb");
        run.Property(r => r.Alternatives).HasColumnType("jsonb");
        run.Property(r => r.Diagnostics).HasColumnType("jsonb");
        run.Property(r => r.Version).IsRowVersion();
        run.Ignore(r => r.IsTerminal);
        run.Ignore(r => r.NextCallIsRepair);
        run.HasIndex(r => new { r.Status, r.CreatedAt });
        run.HasIndex(r => new { r.OwnerId, r.CreatedAt });
        run.HasIndex(r => r.CurrentBuildJobId);
        // At most one unfinished run per profile, enforced by the database as well as the application.
        run.HasIndex(r => r.ProfileId).IsUnique().HasFilter("\"Status\" IN ('queued', 'generating', 'building')")
            .HasDatabaseName("IX_GenerationRuns_ProfileId_Active");
        run.HasOne<Profile>().WithMany().HasForeignKey(r => r.ProfileId).OnDelete(DeleteBehavior.Restrict);
        run.HasMany(r => r.Steps).WithOne().HasForeignKey(s => s.RunId).OnDelete(DeleteBehavior.Cascade);
        run.Navigation(r => r.Steps).UsePropertyAccessMode(PropertyAccessMode.Field);

        var step = modelBuilder.Entity<GenerationStep>();
        step.ToTable("GenerationSteps");
        step.HasKey(s => s.Id);
        step.Property(s => s.Id).ValueGeneratedNever();
        step.Property(s => s.Kind).HasMaxLength(16);
        step.Property(s => s.Outcome).HasMaxLength(16);
        step.Property(s => s.WorkerId).HasMaxLength(100);
        step.Property(s => s.Provider).HasMaxLength(100);
        step.Property(s => s.Model).HasMaxLength(100);
        step.Property(s => s.PromptVersion).HasMaxLength(100);
        step.Property(s => s.BuildOutcome).HasMaxLength(16);
        step.Property(s => s.Diagnostics).HasColumnType("jsonb");
        step.HasIndex(s => new { s.RunId, s.Number }).IsUnique();

        var publication = modelBuilder.Entity<ProfilePublication>();
        publication.ToTable("ProfilePublications", table =>
            table.HasCheckConstraint("CK_ProfilePublications_Version", "\"Version\" >= 1"));
        publication.HasKey(p => p.ProfileId);
        publication.Property(p => p.Version).IsConcurrencyToken();
        publication.HasIndex(p => p.ArtifactId);
        publication.HasOne<Profile>().WithOne().HasForeignKey<ProfilePublication>(p => p.ProfileId).OnDelete(DeleteBehavior.Cascade);
        publication.HasOne<ProfileArtifact>().WithMany().HasForeignKey(p => p.ArtifactId).OnDelete(DeleteBehavior.Restrict);

        var audit = modelBuilder.Entity<PublicationAudit>();
        audit.ToTable("PublicationAudits", table =>
            table.HasCheckConstraint("CK_PublicationAudits_Action", "\"Action\" IN ('publish', 'unpublish', 'rollback')"));
        audit.HasKey(a => a.Id);
        audit.Property(a => a.Id).ValueGeneratedNever();
        audit.Property(a => a.Action).HasMaxLength(16);
        audit.Property(a => a.CorrelationId).HasMaxLength(100);
        audit.HasIndex(a => new { a.ProfileId, a.CreatedAt });
        audit.HasOne<Profile>().WithMany().HasForeignKey(a => a.ProfileId).OnDelete(DeleteBehavior.Restrict);
        audit.HasOne<PublicationValidation>().WithMany().HasForeignKey(a => a.ValidationId).OnDelete(DeleteBehavior.Restrict);
        audit.HasOne<ModerationReview>().WithMany().HasForeignKey(a => a.ModerationReviewId).OnDelete(DeleteBehavior.Restrict);

        var moderation = modelBuilder.Entity<ModerationReview>();
        moderation.ToTable("ModerationReviews", table =>
            table.HasCheckConstraint("CK_ModerationReviews_Status",
                "\"Status\" IN ('pending_ai', 'pending_human', 'approved', 'rejected')"));
        moderation.HasKey(r => r.Id);
        moderation.Property(r => r.Id).ValueGeneratedNever();
        moderation.Property(r => r.Status).HasConversion(
            status => ModerationStatusName(status),
            value => ParseModerationStatus(value)).HasMaxLength(16);
        moderation.Property(r => r.AiProvider).HasMaxLength(100);
        moderation.Property(r => r.AiModel).HasMaxLength(100);
        moderation.Property(r => r.AiCategories).HasMaxLength(1000);
        moderation.Property(r => r.AiReason).HasMaxLength(ModerationReview.MaxReasonLength);
        moderation.Property(r => r.AppealNotes).HasMaxLength(ModerationReview.MaxReasonLength);
        moderation.Property(r => r.HumanNotes).HasMaxLength(ModerationReview.MaxReasonLength);
        moderation.Property(r => r.Version).IsRowVersion();
        moderation.Ignore(r => r.IsApproved);
        moderation.Ignore(r => r.IsTerminal);
        moderation.HasIndex(r => new { r.Status, r.CreatedAt });
        moderation.HasIndex(r => r.LeaseExpiresAt);
        moderation.HasIndex(r => new { r.ProfileId, r.ArtifactId }).IsUnique();
        moderation.HasOne<Profile>().WithMany().HasForeignKey(r => r.ProfileId).OnDelete(DeleteBehavior.Restrict);
        moderation.HasOne<ProfileArtifact>().WithMany().HasForeignKey(r => r.ArtifactId).OnDelete(DeleteBehavior.Restrict);

        var revocation = modelBuilder.Entity<ArtifactRevocation>();
        revocation.ToTable("ArtifactRevocations");
        revocation.HasKey(r => r.Id);
        revocation.Property(r => r.Id).ValueGeneratedNever();
        revocation.Property(r => r.Reason).HasMaxLength(ArtifactRevocation.MaxReasonLength);
        revocation.HasIndex(r => r.ArtifactId).IsUnique();
        revocation.HasIndex(r => new { r.ProfileId, r.CreatedAt });
        revocation.HasOne<Profile>().WithMany().HasForeignKey(r => r.ProfileId).OnDelete(DeleteBehavior.Restrict);
        revocation.HasOne<ProfileArtifact>().WithMany().HasForeignKey(r => r.ArtifactId).OnDelete(DeleteBehavior.Restrict);

        var avatarJob = modelBuilder.Entity<AvatarJob>();
        avatarJob.ToTable("AvatarJobs", table =>
        {
            table.HasCheckConstraint("CK_AvatarJobs_Status", "\"Status\" IN ('queued', 'processing', 'completed', 'failed')");
            table.HasCheckConstraint("CK_AvatarJobs_Attempts", "\"AttemptCount\" BETWEEN 0 AND 3");
        });
        avatarJob.HasKey(j => j.Id);
        avatarJob.Property(j => j.Id).ValueGeneratedNever();
        avatarJob.Property(j => j.Status).HasConversion(
            status => AvatarStatusName(status),
            value => ParseAvatarStatus(value)).HasMaxLength(16);
        avatarJob.Property(j => j.OriginalBytes).HasColumnType("bytea");
        avatarJob.Property(j => j.FailureReason).HasMaxLength(AvatarJob.MaxFailureLength);
        avatarJob.Property(j => j.Version).IsRowVersion();
        avatarJob.HasIndex(j => new { j.Status, j.CreatedAt });
        avatarJob.HasIndex(j => j.LeaseExpiresAt);
        avatarJob.HasOne<Profile>().WithMany().HasForeignKey(j => j.ProfileId).OnDelete(DeleteBehavior.Cascade);
        avatarJob.HasOne<ProfileAsset>().WithMany().HasForeignKey(j => j.AssetId).OnDelete(DeleteBehavior.SetNull);

        var asset = modelBuilder.Entity<ProfileAsset>();
        asset.ToTable("ProfileAssets", table =>
        {
            table.HasCheckConstraint("CK_ProfileAssets_Dimensions",
                "\"Width\" BETWEEN 1 AND 512 AND \"Height\" BETWEEN 1 AND 512");
        });
        asset.HasKey(a => a.Id);
        asset.Property(a => a.Id).ValueGeneratedNever();
        asset.Property(a => a.ContentType).HasMaxLength(32).HasDefaultValue("image/webp");
        asset.Property(a => a.Bytes).HasColumnType("bytea");
        asset.Property(a => a.Sha256).HasMaxLength(64).IsFixedLength();
        asset.HasIndex(a => new { a.ProfileId, a.CreatedAt });
        asset.HasOne<Profile>().WithMany().HasForeignKey(a => a.ProfileId).OnDelete(DeleteBehavior.Cascade);

        var validation = modelBuilder.Entity<PublicationValidation>();
        validation.ToTable("PublicationValidations", table =>
            table.HasCheckConstraint("CK_PublicationValidations_Status", "\"Status\" IN ('accepted')"));
        validation.HasKey(v => v.Id);
        validation.Property(v => v.Id).ValueGeneratedNever();
        validation.Property(v => v.Status).HasMaxLength(16);
        validation.Property(v => v.Report).HasColumnType("jsonb");
        validation.HasIndex(v => new { v.ProfileId, v.CreatedAt });
        validation.HasOne<Profile>().WithMany().HasForeignKey(v => v.ProfileId).OnDelete(DeleteBehavior.Restrict);
        validation.HasOne<ProfileArtifact>().WithMany().HasForeignKey(v => v.ArtifactId).OnDelete(DeleteBehavior.Restrict);

        var outbox = modelBuilder.Entity<OutboxMessage>();
        outbox.ToTable("OutboxMessages");
        outbox.HasKey(m => m.EventId);
        outbox.Property(m => m.EventType).HasMaxLength(100);
        outbox.Property(m => m.Producer).HasMaxLength(100);
        outbox.Property(m => m.CorrelationId).HasMaxLength(100);
        outbox.Property(m => m.CausationId).HasMaxLength(100);
        outbox.Property(m => m.Payload).HasColumnType("jsonb");
        outbox.HasIndex(m => new { m.ProcessedAt, m.OccurredAt });

        var accountProjection = modelBuilder.Entity<AccountStatusProjection>();
        accountProjection.ToTable("AccountStatusProjections", table =>
            table.HasCheckConstraint("CK_AccountStatusProjections_Status",
                "\"Status\" IN ('Active','Suspended','DeletionRequested')"));
        accountProjection.HasKey(projection => projection.AccountId);
        accountProjection.Property(projection => projection.Status).HasMaxLength(32).IsRequired();
        accountProjection.Property(projection => projection.Version).IsConcurrencyToken();

        var inbox = modelBuilder.Entity<AccountLifecycleInboxMessage>();
        inbox.ToTable("AccountLifecycleInboxMessages");
        inbox.HasKey(message => message.EventId);
        inbox.HasIndex(message => message.AccountId);
    }

    private static string ModerationStatusName(ModerationStatus status) => status switch
    {
        ModerationStatus.PendingAi => "pending_ai",
        ModerationStatus.PendingHuman => "pending_human",
        ModerationStatus.Approved => "approved",
        ModerationStatus.Rejected => "rejected",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    private static ModerationStatus ParseModerationStatus(string value) => value switch
    {
        "pending_ai" => ModerationStatus.PendingAi,
        "pending_human" => ModerationStatus.PendingHuman,
        "approved" => ModerationStatus.Approved,
        "rejected" => ModerationStatus.Rejected,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    private static string AvatarStatusName(AvatarJobStatus status) => status switch
    {
        AvatarJobStatus.Queued => "queued",
        AvatarJobStatus.Processing => "processing",
        AvatarJobStatus.Completed => "completed",
        AvatarJobStatus.Failed => "failed",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    private static AvatarJobStatus ParseAvatarStatus(string value) => value switch
    {
        "queued" => AvatarJobStatus.Queued,
        "processing" => AvatarJobStatus.Processing,
        "completed" => AvatarJobStatus.Completed,
        "failed" => AvatarJobStatus.Failed,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };
}
