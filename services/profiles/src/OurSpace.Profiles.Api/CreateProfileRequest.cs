namespace OurSpace.Profiles.Api;

public sealed record CreateProfileRequest(string? DisplayName, string? Bio, string? Handle);
