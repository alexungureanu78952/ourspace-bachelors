using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Infrastructure;

public sealed class EfAccountStatusLookup(ProfilesDbContext database) : IAccountStatusLookup
{
    public async Task<bool> IsPubliclyVisibleAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var status = await database.AccountStatusProjections.AsNoTracking()
            .Where(projection => projection.AccountId == accountId)
            .Select(projection => projection.Status)
            .SingleOrDefaultAsync(cancellationToken);
        // Accounts created before event delivery have no projection row yet and remain visible as Active.
        return status is null || string.Equals(status, "Active", StringComparison.Ordinal);
    }
}
