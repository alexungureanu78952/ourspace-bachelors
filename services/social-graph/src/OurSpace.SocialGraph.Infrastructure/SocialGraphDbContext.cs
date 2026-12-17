using Microsoft.EntityFrameworkCore;
using OurSpace.SocialGraph.Domain;

namespace OurSpace.SocialGraph.Infrastructure;

public sealed class GraphOutboxMessage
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

public sealed class SocialGraphDbContext(DbContextOptions<SocialGraphDbContext> options) : DbContext(options)
{
    public DbSet<FriendRequest> FriendRequests => Set<FriendRequest>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();
    public DbSet<GraphOutboxMessage> OutboxMessages => Set<GraphOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var request = modelBuilder.Entity<FriendRequest>();
        request.ToTable("FriendRequests", table =>
        {
            table.HasCheckConstraint("CK_FriendRequests_DifferentUsers", "\"RequesterId\" <> \"AddresseeId\"");
            table.HasCheckConstraint("CK_FriendRequests_CanonicalPair", "\"UserLowId\" < \"UserHighId\"");
            table.HasCheckConstraint("CK_FriendRequests_Status",
                "\"Status\" IN ('pending','accepted','declined','cancelled')");
        });
        request.HasKey(item => item.Id);
        request.Property(item => item.Status).HasConversion(
            status => StatusName(status),
            value => ParseStatus(value)).HasMaxLength(16);
        request.HasIndex(item => new { item.UserLowId, item.UserHighId })
            .IsUnique()
            .HasFilter("\"Status\" = 'pending'")
            .HasDatabaseName("IX_FriendRequests_PendingPair");
        request.HasIndex(item => new { item.AddresseeId, item.Status, item.CreatedAt });
        request.HasIndex(item => new { item.RequesterId, item.Status, item.CreatedAt });

        var friendship = modelBuilder.Entity<Friendship>();
        friendship.ToTable("Friendships", table =>
        {
            table.HasCheckConstraint("CK_Friendships_CanonicalPair", "\"UserLowId\" < \"UserHighId\"");
        });
        friendship.HasKey(item => item.Id);
        friendship.HasIndex(item => new { item.UserLowId, item.UserHighId })
            .IsUnique()
            .HasDatabaseName("IX_Friendships_Pair");
        friendship.HasIndex(item => item.UserHighId);

        var block = modelBuilder.Entity<UserBlock>();
        block.ToTable("UserBlocks", table =>
        {
            table.HasCheckConstraint("CK_UserBlocks_DifferentUsers", "\"BlockerId\" <> \"BlockedId\"");
        });
        block.HasKey(item => item.Id);
        block.HasIndex(item => new { item.BlockerId, item.BlockedId })
            .IsUnique()
            .HasDatabaseName("IX_UserBlocks_Pair");
        block.HasIndex(item => item.BlockedId);

        var outbox = modelBuilder.Entity<GraphOutboxMessage>();
        outbox.ToTable("GraphOutboxMessages");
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

    private static string StatusName(FriendRequestStatus status) => status switch
    {
        FriendRequestStatus.Pending => "pending",
        FriendRequestStatus.Accepted => "accepted",
        FriendRequestStatus.Declined => "declined",
        FriendRequestStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    private static FriendRequestStatus ParseStatus(string value) => value switch
    {
        "pending" => FriendRequestStatus.Pending,
        "accepted" => FriendRequestStatus.Accepted,
        "declined" => FriendRequestStatus.Declined,
        "cancelled" => FriendRequestStatus.Cancelled,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };
}

public sealed class SocialGraphDesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<SocialGraphDbContext>
{
    public SocialGraphDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<SocialGraphDbContext>()
        .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__SocialGraph") ??
            "Host=127.0.0.1;Database=ourspace_social_graph;Username=ourspace_social_graph")
        .Options);
}
