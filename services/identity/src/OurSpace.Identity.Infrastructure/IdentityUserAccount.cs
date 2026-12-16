using Microsoft.AspNetCore.Identity;

namespace OurSpace.Identity.Infrastructure;

public sealed class IdentityUserAccount : IdentityUser<Guid>
{
    public AccountStatus Status { get; set; } = AccountStatus.Active;
    public long AccountVersion { get; set; } = 1;
}
