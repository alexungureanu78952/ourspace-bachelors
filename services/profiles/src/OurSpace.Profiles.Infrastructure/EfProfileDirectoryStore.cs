using Microsoft.EntityFrameworkCore;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Infrastructure;

public sealed class EfProfileDirectoryStore(ProfilesDbContext database) : IProfileDirectoryStore
{
    public async Task<IReadOnlyList<Profile>> SearchAsync(
        string query, Guid excludeOwnerId, int limit, CancellationToken cancellationToken)
    {
        var pattern = "%" + EscapeLike(query) + "%";
        return await database.Profiles.AsNoTracking()
            .Where(profile => !profile.IsArchived &&
                profile.OwnerId != excludeOwnerId &&
                !database.AccountStatusProjections.Any(projection =>
                    projection.AccountId == profile.OwnerId &&
                    projection.Status != "Active") &&
                (EF.Functions.ILike(profile.Handle, pattern, "\\") ||
                    EF.Functions.ILike(profile.DisplayName, pattern, "\\")))
            .OrderBy(profile => profile.DisplayName)
            .ThenBy(profile => profile.Handle)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Profile>> FindByOwnersAsync(
        IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken)
    {
        var ids = ownerIds.ToArray();
        if (ids.Length == 0) return [];
        return await database.Profiles.AsNoTracking()
            .Where(profile => !profile.IsArchived &&
                ids.Contains(profile.OwnerId) &&
                !database.AccountStatusProjections.Any(projection =>
                    projection.AccountId == profile.OwnerId &&
                    projection.Status != "Active"))
            .ToListAsync(cancellationToken);
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}
