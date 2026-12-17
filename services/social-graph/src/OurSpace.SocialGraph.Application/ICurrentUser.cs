namespace OurSpace.SocialGraph.Application;

public interface ICurrentUser
{
    Guid? UserId { get; }

    /// <summary>The account version claim carried by the caller's token, if present and valid.</summary>
    long? AccountVersion { get; }
}
