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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var profile = modelBuilder.Entity<Profile>();
        profile.ToTable("Profiles", table => table.HasCheckConstraint("CK_Profiles_DisplayName", "char_length(btrim(\"DisplayName\")) BETWEEN 1 AND 200"));
        profile.HasKey(p => p.Id);
        profile.Property(p => p.DisplayName).HasMaxLength(200).IsRequired();
        profile.Property(p => p.Bio).HasMaxLength(500).IsRequired().HasDefaultValue(string.Empty);
        profile.HasIndex(p => p.OwnerId).IsUnique().HasFilter("NOT \"IsArchived\"");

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

        var outbox = modelBuilder.Entity<OutboxMessage>();
        outbox.ToTable("OutboxMessages");
        outbox.HasKey(m => m.EventId);
        outbox.Property(m => m.EventType).HasMaxLength(100);
        outbox.Property(m => m.Producer).HasMaxLength(100);
        outbox.Property(m => m.CorrelationId).HasMaxLength(100);
        outbox.Property(m => m.CausationId).HasMaxLength(100);
        outbox.Property(m => m.Payload).HasColumnType("jsonb");
        outbox.HasIndex(m => new { m.ProcessedAt, m.OccurredAt });
    }
}
