using OurSpace.Profiles.Domain;
using Xunit;

namespace OurSpace.Profiles.UnitTests;

public sealed class SourceBundleV2Tests
{
    [Fact]
    public void DocumentCanonicalJsonMatchesTheRuntimeSerializer()
    {
        var bundle = SourceBundleV2.CreateDocument("{}");
        Assert.Equal(
            """{"files":{"profile.json":"{}"},"manifest":{"authoring":"document","entryPoint":"profile.json","policyVersion":"profile-policy-v2","runtimeVersion":"profile-runtime-v2","schemaVersion":"profile-source-v2"}}""",
            bundle.CanonicalJson);
        Assert.Equal(CanonicalJson.Sha256Hex(bundle.CanonicalJson), bundle.Digest);
    }

    [Fact]
    public void CodeCanonicalJsonMatchesTheRuntimeSerializer()
    {
        var bundle = SourceBundleV2.CreateCode("<main />", ".x { color: #ffffff; }");
        Assert.Equal(
            """{"files":{"Profile.tsx":"<main />","styles.css":".x { color: #ffffff; }"},"manifest":{"authoring":"code","entryPoint":"Profile.tsx","policyVersion":"profile-policy-v2","runtimeVersion":"profile-runtime-v2","schemaVersion":"profile-source-v2"}}""",
            bundle.CanonicalJson);
    }

    [Fact]
    public void ManifestAndFileRulesAreEnforced()
    {
        Assert.Throws<RevisionRejectedException>(() => SourceBundleV2.Create(
            "profile-source-v1", "profile-runtime-v2", "profile-policy-v2", "profile.json", "document", "{}", "", ""));
        Assert.Throws<RevisionRejectedException>(() => SourceBundleV2.Create(
            "profile-source-v2", "profile-runtime-v2", "profile-policy-v2", "Profile.tsx", "document", "{}", "", ""));
        Assert.Throws<RevisionRejectedException>(() => SourceBundleV2.Create(
            "profile-source-v2", "profile-runtime-v2", "profile-policy-v2", "profile.json", "document", "{}", "<main />", ""));
        Assert.Throws<RevisionRejectedException>(() => SourceBundleV2.Create(
            "profile-source-v2", "profile-runtime-v2", "profile-policy-v2", "Profile.tsx", "slide", "", "<main />", ""));
        Assert.Throws<RevisionRejectedException>(() => SourceBundleV2.CreateDocument(new string('a', 32_769)));
    }
}
