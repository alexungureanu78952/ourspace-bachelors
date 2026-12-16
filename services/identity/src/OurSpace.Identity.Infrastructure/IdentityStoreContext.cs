using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace OurSpace.Identity.Infrastructure;

public sealed class IdentityStoreContext(DbContextOptions<IdentityStoreContext> options)
    : IdentityDbContext<IdentityUserAccount, IdentityRole<Guid>, Guid>(options)
{
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.UseOpenIddict();
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        var account = builder.Entity<IdentityUserAccount>();
        account.HasIndex(user => user.NormalizedEmail).IsUnique();
        account.Property(user => user.Status).HasConversion<string>().HasMaxLength(32).HasDefaultValue(AccountStatus.Active);
        account.Property(user => user.AccountVersion).HasDefaultValue(1L);
        account.ToTable("AspNetUsers", table =>
            table.HasCheckConstraint("CK_AspNetUsers_Status", "\"Status\" IN ('Active','Suspended','DeletionRequested')"));
    }
}
