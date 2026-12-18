using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Application;

public sealed class GenerationSettings
{
    public int MaxModelCalls { get; set; } = GenerationRun.DefaultMaxModelCalls;
    public int MaxTokensPerRun { get; set; } = GenerationRun.DefaultMaxTokens;
    public int MaxRunsPerOwnerPerDay { get; set; } = 20;
}
