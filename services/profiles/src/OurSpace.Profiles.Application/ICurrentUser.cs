namespace OurSpace.Profiles.Application;

public interface ICurrentUser
{
    Guid? UserId { get; }

    /// <summary>Checks a role claim issued by the identity provider. Roles are never inferred from local settings.</summary>
    bool IsInRole(string role);
}
