using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OurSpace.Bff.Infrastructure;

public sealed class SessionRecord
{
    public string Id { get; set; } = string.Empty;
    public byte[] Payload { get; set; } = [];
    public DateTimeOffset ExpiresAt { get; set; }
    public Guid? AccountId { get; set; }
    public long? AccountVersion { get; set; }
}

public sealed class AccountStatusProjection
{
    public Guid AccountId { get; set; }
    public string Status { get; set; } = "Active";
    public long Version { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AccountLifecycleInboxMessage
{
    public Guid EventId { get; set; }
    public Guid AccountId { get; set; }
    public long AccountVersion { get; set; }
    public DateTimeOffset ProcessedAt { get; set; }
}

public sealed class SessionDbContext(DbContextOptions<SessionDbContext> options) : DbContext(options)
{
    public DbSet<SessionRecord> Sessions => Set<SessionRecord>();
    public DbSet<AccountStatusProjection> AccountStatusProjections => Set<AccountStatusProjection>();
    public DbSet<AccountLifecycleInboxMessage> AccountLifecycleInboxMessages => Set<AccountLifecycleInboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var session = modelBuilder.Entity<SessionRecord>();
        session.ToTable("BffSessions");
        session.HasKey(record => record.Id);
        session.Property(record => record.Id).HasMaxLength(64);
        session.HasIndex(record => record.ExpiresAt);
        session.HasIndex(record => new { record.AccountId, record.AccountVersion });

        var projection = modelBuilder.Entity<AccountStatusProjection>();
        projection.ToTable("AccountStatusProjections", table =>
            table.HasCheckConstraint("CK_AccountStatusProjections_Status",
                "\"Status\" IN ('Active','Suspended','DeletionRequested')"));
        projection.HasKey(item => item.AccountId);
        projection.Property(item => item.Status).HasMaxLength(32).IsRequired();
        projection.Property(item => item.Version).IsConcurrencyToken();

        var inbox = modelBuilder.Entity<AccountLifecycleInboxMessage>();
        inbox.ToTable("AccountLifecycleInboxMessages");
        inbox.HasKey(message => message.EventId);
        inbox.HasIndex(message => message.AccountId);
    }
}

public sealed class SessionDesignTimeFactory : IDesignTimeDbContextFactory<SessionDbContext>
{
    public SessionDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<SessionDbContext>()
        .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__Bff") ?? "Host=127.0.0.1;Database=ourspace_bff;Username=ourspace_bff").Options);
}
