using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace OurSpace.Identity.Infrastructure;

public sealed class IdentityStoreContext(DbContextOptions<IdentityStoreContext> options)
    : IdentityDbContext<IdentityUserAccount, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<IdentityOutboxMessage> OutboxMessages => Set<IdentityOutboxMessage>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseOpenIddict();
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        var account = builder.Entity<IdentityUserAccount>();
        account.HasIndex(user => user.NormalizedEmail).IsUnique();
        account.Property(user => user.Status).HasConversion<string>().HasMaxLength(32).HasDefaultValue(AccountStatus.Active);
        account.Property(user => user.AccountVersion).HasDefaultValue(1L).IsConcurrencyToken();
        account.ToTable("AspNetUsers", table =>
            table.HasCheckConstraint("CK_AspNetUsers_Status", "\"Status\" IN ('Active','Suspended','DeletionRequested')"));

        var outbox = builder.Entity<IdentityOutboxMessage>();
        outbox.ToTable("IdentityOutboxMessages");
        outbox.HasKey(message => message.EventId);
        outbox.Property(message => message.EventType).HasMaxLength(100);
        outbox.Property(message => message.Producer).HasMaxLength(100);
        outbox.Property(message => message.CorrelationId).HasMaxLength(100);
        outbox.Property(message => message.CausationId).HasMaxLength(100);
        outbox.Property(message => message.Payload).HasColumnType("jsonb");
        outbox.Property(message => message.LastError).HasMaxLength(2000);
        outbox.HasIndex(message => new { message.ProcessedAt, message.OccurredAt });
        outbox.HasIndex(message => new { message.AccountId, message.AccountVersion });
    }
}
