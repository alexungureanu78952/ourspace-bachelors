using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Infrastructure;

public sealed class EfProfileStore(ProfilesDbContext database) : IProfileStore
{
    public async Task AddAsync(Profile profile, CancellationToken cancellationToken)
    {
        // A new profile claims a retained username immediately; this is the "until someone else requests it" rule.
        var claimed = await database.HandleAliases
            .SingleOrDefaultAsync(alias => alias.Handle == profile.Handle, cancellationToken);
        if (claimed is not null) database.HandleAliases.Remove(claimed);
        database.Profiles.Add(profile);
        // Every profile has an explicit unpublished publication version from birth.
        database.Publications.Add(ProfilePublication.Create(profile.Id, profile.OwnerId, profile.CreatedAt));
        database.OutboxMessages.Add(new OutboxMessage
        {
            EventId = Guid.NewGuid(),
            EventType = "profiles.profile-created.v1",
            SchemaVersion = 1,
            CorrelationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
            AggregateId = profile.Id,
            AggregateVersion = 1,
            OccurredAt = profile.CreatedAt,
            Payload = JsonSerializer.Serialize(new { profileId = profile.Id, ownerId = profile.OwnerId }),
        });
        // EF commits the profile and event in the same local transaction.
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Profiles_OwnerId" })
        {
            throw new ProfileAlreadyExistsException(exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Profiles_Handle" })
        {
            throw new ProfileValidationException("This username is already taken.");
        }
    }

    public Task<Profile?> FindAsync(Guid profileId, CancellationToken cancellationToken) =>
        database.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.Id == profileId && !p.IsArchived, cancellationToken);

    public Task<Profile?> FindByOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        database.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.OwnerId == ownerId && !p.IsArchived, cancellationToken);

    public async Task<Profile?> FindByHandleAsync(string handle, CancellationToken cancellationToken)
    {
        var normalized = handle.Trim().ToLowerInvariant();
        var current = await database.Profiles.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Handle == normalized && !p.IsArchived, cancellationToken);
        if (current is not null) return current;
        return await (from alias in database.HandleAliases.AsNoTracking()
                      join profile in database.Profiles.AsNoTracking() on alias.ProfileId equals profile.Id
                      where alias.Handle == normalized && !profile.IsArchived
                      select profile).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task UpdateAsync(Profile profile, CancellationToken cancellationToken) =>
        await SaveAsync(profile, null, cancellationToken);

    public async Task SaveHandleChangeAsync(
        Profile profile, string previousHandle, DateTimeOffset now, CancellationToken cancellationToken)
    {
        database.Profiles.Update(profile);
        var claimed = await database.HandleAliases
            .SingleOrDefaultAsync(alias => alias.Handle == profile.Handle, cancellationToken);
        if (claimed is not null) database.HandleAliases.Remove(claimed);
        if (!string.Equals(previousHandle, profile.Handle, StringComparison.Ordinal))
        {
            var existing = await database.HandleAliases
                .SingleOrDefaultAsync(alias => alias.Handle == previousHandle, cancellationToken);
            if (existing is null)
            {
                database.HandleAliases.Add(ProfileHandleAlias.Create(previousHandle, profile.Id, now));
            }
            else if (existing.ProfileId != profile.Id)
            {
                // A stale alias belongs to a released handle; the current owner of the handle wins.
                database.HandleAliases.Remove(existing);
                database.HandleAliases.Add(ProfileHandleAlias.Create(previousHandle, profile.Id, now));
            }
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrentUpdateException(exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Profiles_Handle" })
        {
            throw new ProfileValidationException("This username is already taken.");
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_ProfileHandleAliases" })
        {
            throw new ProfileValidationException("This username was just taken.");
        }
    }

    public async Task UpdateContentAsync(Profile profile, int expectedVersion, CancellationToken cancellationToken) =>
        await SaveAsync(profile, expectedVersion, cancellationToken);

    private async Task SaveAsync(Profile profile, int? expectedVersion, CancellationToken cancellationToken)
    {
        var entry = database.Profiles.Update(profile);
        if (expectedVersion is { } version)
        {
            // The caller checked If-Match; make the database check the same version atomically.
            entry.Property(p => p.ContentVersion).OriginalValue = version;
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrentUpdateException(exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Profiles_Handle" })
        {
            throw new ProfileValidationException("This username is already taken.");
        }
    }
}
