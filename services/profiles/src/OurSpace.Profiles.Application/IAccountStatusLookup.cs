namespace OurSpace.Profiles.Application;

/// <summary>Local account-status projection used for public delivery visibility decisions.</summary>
public interface IAccountStatusLookup
{
    Task<bool> IsPubliclyVisibleAsync(Guid accountId, CancellationToken cancellationToken);
}
