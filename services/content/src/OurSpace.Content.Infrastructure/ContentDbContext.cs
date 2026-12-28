using Microsoft.EntityFrameworkCore;
using OurSpace.Content.Domain;

namespace OurSpace.Content.Infrastructure;

public sealed class PostIdempotencyRecord
{
    public Guid AuthorId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string RequestHash { get; set; } = string.Empty;
    public string ResponseJson { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ContentOutboxMessage
{
    public Guid EventId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public int SchemaVersion { get; set; } = 1;
    public string Producer { get; set; } = string.Empty;
    public Guid AggregateId { get; set; }
    public long AggregateVersion { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public string? CausationId { get; set; }
    public string Payload { get; set; } = string.Empty;
    public DateTimeOffset? ProcessedAt { get; set; }
    public int AttemptCount { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }
    public string? LastError { get; set; }
}

public sealed class PostMedia
{
    public Guid PostId { get; set; }
    public Guid MediaId { get; set; }
    public int Position { get; set; }
    public string? Alt { get; set; }
}

public sealed class ContentDbContext(DbContextOptions<ContentDbContext> options) : DbContext(options)
{
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostMedia> PostMedia => Set<PostMedia>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<MediaVariant> MediaVariants => Set<MediaVariant>();
    public DbSet<PostIdempotencyRecord> PostIdempotencyRecords => Set<PostIdempotencyRecord>();
    public DbSet<ContentOutboxMessage> OutboxMessages => Set<ContentOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var post = modelBuilder.Entity<Post>();
        post.ToTable("Posts", table =>
        {
            table.HasCheckConstraint("CK_Posts_Audience", "\"Audience\" IN ('public','friends','private')");
            table.HasCheckConstraint("CK_Posts_Status", "\"Status\" IN ('active','deleted','removed')");
            table.HasCheckConstraint("CK_Posts_Version", "\"Version\" >= 1");
        });
        post.HasKey(item => item.Id);
        post.Property(item => item.Title).HasMaxLength(PostRules.MaxTitleLength);
        post.Property(item => item.Body).HasMaxLength(PostRules.MaxBodyLength);
        post.Property(item => item.Audience).HasConversion(
            audience => PostRules.AudienceName(audience),
            value => ParseAudience(value)).HasMaxLength(16);
        post.Property(item => item.Status).HasConversion(
            status => PostRules.StatusName(status),
            value => ParseStatus(value)).HasMaxLength(16);
        post.Property(item => item.Version).IsConcurrencyToken();
        post.HasIndex(item => new { item.AuthorId, item.CreatedAt, item.Id });
        post.HasIndex(item => new { item.AuthorId, item.Status, item.CreatedAt });

        var idempotency = modelBuilder.Entity<PostIdempotencyRecord>();
        idempotency.ToTable("PostIdempotencyRecords");
        idempotency.HasKey(item => new { item.AuthorId, item.Key });
        idempotency.Property(item => item.Key).HasMaxLength(PostRules.MaxIdempotencyKeyLength);
        idempotency.Property(item => item.RequestHash).HasMaxLength(64);
        idempotency.Property(item => item.ResponseJson).HasColumnType("jsonb");

        var media = modelBuilder.Entity<MediaAsset>();
        media.ToTable("MediaAssets", table =>
        {
            table.HasCheckConstraint("CK_MediaAssets_Kind", "\"Kind\" IN ('image','audio','video')");
            table.HasCheckConstraint("CK_MediaAssets_Status", "\"Status\" IN ('queued','processing','ready','failed')");
            table.HasCheckConstraint("CK_MediaAssets_Attempts", "\"AttemptCount\" BETWEEN 0 AND 3");
            table.HasCheckConstraint("CK_MediaAssets_OriginalSize", "\"OriginalSizeBytes\" > 0");
        });
        media.HasKey(item => item.Id);
        media.Property(item => item.Id).ValueGeneratedNever();
        media.Property(item => item.Kind).HasConversion(
            kind => MediaPolicy.KindName(kind),
            value => ParseMediaKind(value)).HasMaxLength(16);
        media.Property(item => item.Status).HasConversion(
            status => MediaPolicy.StatusName(status),
            value => ParseMediaStatus(value)).HasMaxLength(16);
        media.Property(item => item.DeclaredContentType).HasMaxLength(100);
        media.Property(item => item.OriginalBytes).HasColumnType("bytea");
        media.Property(item => item.FailureReason).HasMaxLength(MediaAsset.MaxFailureLength);
        media.Property(item => item.Version).IsRowVersion();
        media.HasIndex(item => new { item.Status, item.CreatedAt });
        media.HasIndex(item => item.LeaseExpiresAt);
        media.HasIndex(item => item.OwnerId);
        media.HasMany(item => item.Variants).WithOne().HasForeignKey(variant => variant.MediaId)
            .OnDelete(DeleteBehavior.Cascade);

        var variant = modelBuilder.Entity<MediaVariant>();
        variant.ToTable("MediaVariants");
        variant.HasKey(item => item.Id);
        variant.Property(item => item.Id).ValueGeneratedNever();
        variant.Property(item => item.Name).HasMaxLength(32);
        variant.Property(item => item.ContentType).HasMaxLength(64);
        variant.Property(item => item.Bytes).HasColumnType("bytea");
        variant.Property(item => item.Sha256).HasMaxLength(64).IsFixedLength();
        variant.HasIndex(item => new { item.MediaId, item.Name }).IsUnique();

        var postMedia = modelBuilder.Entity<PostMedia>();
        postMedia.ToTable("PostMedia", table =>
        {
            table.HasCheckConstraint("CK_PostMedia_Position", "\"Position\" BETWEEN 0 AND 3");
        });
        postMedia.HasKey(item => new { item.PostId, item.MediaId });
        postMedia.Property(item => item.Alt).HasMaxLength(MediaPolicy.MaxAltLength);
        postMedia.HasIndex(item => item.MediaId);
        postMedia.HasOne<Post>().WithMany().HasForeignKey(item => item.PostId).OnDelete(DeleteBehavior.Cascade);
        postMedia.HasOne<MediaAsset>().WithMany().HasForeignKey(item => item.MediaId).OnDelete(DeleteBehavior.Cascade);

        var outbox = modelBuilder.Entity<ContentOutboxMessage>();
        outbox.ToTable("ContentOutboxMessages");
        outbox.HasKey(message => message.EventId);
        outbox.Property(message => message.EventType).HasMaxLength(100);
        outbox.Property(message => message.Producer).HasMaxLength(100);
        outbox.Property(message => message.CorrelationId).HasMaxLength(100);
        outbox.Property(message => message.CausationId).HasMaxLength(100);
        outbox.Property(message => message.Payload).HasColumnType("jsonb");
        outbox.Property(message => message.LastError).HasMaxLength(2000);
        outbox.HasIndex(message => new { message.ProcessedAt, message.OccurredAt });
        outbox.HasIndex(message => new { message.AggregateId, message.AggregateVersion });
    }

    private static PostAudience ParseAudience(string value) => value switch
    {
        "public" => PostAudience.Public,
        "friends" => PostAudience.Friends,
        "private" => PostAudience.Private,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    private static PostStatus ParseStatus(string value) => value switch
    {
        "active" => PostStatus.Active,
        "deleted" => PostStatus.Deleted,
        "removed" => PostStatus.Removed,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    private static MediaKind ParseMediaKind(string value) => value switch
    {
        "image" => MediaKind.Image,
        "audio" => MediaKind.Audio,
        "video" => MediaKind.Video,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    private static MediaStatus ParseMediaStatus(string value) => value switch
    {
        "queued" => MediaStatus.Queued,
        "processing" => MediaStatus.Processing,
        "ready" => MediaStatus.Ready,
        "failed" => MediaStatus.Failed,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };
}

public sealed class ContentDesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<ContentDbContext>
{
    public ContentDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<ContentDbContext>()
        .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__Content") ??
            "Host=127.0.0.1;Database=ourspace_content;Username=ourspace_content")
        .Options);
}
