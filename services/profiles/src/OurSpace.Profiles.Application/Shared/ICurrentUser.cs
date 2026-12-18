namespace OurSpace.Profiles.Application;

public interface ICurrentUser
{
    Guid? UserId { get; }

    /// <summary>The account version claim carried by the caller's token, if present and valid.</summary>
    long? AccountVersion { get; }

    /// <summary>Checks a role claim issued by the identity provider. Roles are never inferred from local settings.</summary>
    bool IsInRole(string role);
}
