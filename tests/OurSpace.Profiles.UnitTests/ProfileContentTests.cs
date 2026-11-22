using OurSpace.Profiles.Domain;
using Xunit;

namespace OurSpace.Profiles.UnitTests;

public sealed class ProfileContentTests
{
    private static ProfileContent Content() =>
        new(
            "profile-data-v2",
            "Alex",
            "A quiet corner",
            "Curious",
            "My corner of OurSpace.",
            [new ProfileContentSection("about-me", "About me", "A flexible profile.")],
            [new ProfileContentList("music", "Music", ["Ambient", "Jazz"])],
            [new ProfileContentFacts("basics", "Basics", [new ProfileContentFactItem("Location", "Bucharest")])]);

    [Fact]
    public void ValidContentRoundTripsThroughJson()
    {
        var parsed = ProfileContent.Parse(Content().Serialize());
        Assert.Equal("Alex", parsed.DisplayName);
        Assert.Equal("about-me", parsed.Sections[0].Id);
        Assert.Equal("Jazz", parsed.Lists[0].Items[1]);
        Assert.Equal("Bucharest", parsed.Facts[0].Items[0].Value);
    }

    [Fact]
    public void UnknownFieldsAreRejected()
    {
        var json = Content().Serialize().Replace("\"schemaVersion\"", "\"token\":\"secret\",\"schemaVersion\"", StringComparison.Ordinal);
        Assert.Throws<ProfileValidationException>(() => ProfileContent.Parse(json));
    }

    [Fact]
    public void IdentifiersMustBeLowercaseSlugsAndUnique()
    {
        var uppercase = Content() with
        {
            Sections = [new ProfileContentSection("About", "About", string.Empty)],
        };
        Assert.Throws<ProfileValidationException>(() => uppercase.Validate());

        var duplicate = Content() with
        {
            Sections =
            [
                new ProfileContentSection("about", "About", string.Empty),
                new ProfileContentSection("about", "Again", string.Empty),
            ],
        };
        Assert.Throws<ProfileValidationException>(() => duplicate.Validate());
    }

    [Fact]
    public void LimitsAndRequiredTextAreEnforced()
    {
        Assert.Throws<ProfileValidationException>(() => (Content() with { DisplayName = " " }).Validate());
        Assert.Throws<ProfileValidationException>(() => (Content() with { Bio = new string('a', 2001) }).Validate());
        Assert.Throws<ProfileValidationException>(() => (Content() with { Tagline = new string('a', 121) }).Validate());
        Assert.Throws<ProfileValidationException>(() => (Content() with
        {
            Lists = [new ProfileContentList("music", "Music", Enumerable.Repeat("x", 31).ToList())],
        }).Validate());
        Assert.Throws<ProfileValidationException>(() => (Content() with { DisplayName = "Alex\u0000" }).Validate());
    }

    [Fact]
    public void WrongSchemaVersionIsRejected()
    {
        Assert.Throws<ProfileValidationException>(() => (Content() with { SchemaVersion = "profile-data-v1" }).Validate());
    }

    [Fact]
    public void ProfileSetContentKeepsLegacyColumnsAndVersionInStep()
    {
        var profile = Profile.Create(Guid.NewGuid(), Guid.NewGuid(), "Alex", "old", DateTimeOffset.UtcNow);
        Assert.Equal(1, profile.ContentVersion);
        Assert.Equal("Alex", profile.GetContent().DisplayName);

        profile.SetContent(Content());
        Assert.Equal(2, profile.ContentVersion);
        Assert.Equal("Alex", profile.DisplayName);
        Assert.Equal("My corner of OurSpace.", profile.Bio);
        Assert.Equal("A quiet corner", profile.GetContent().Tagline);

        profile.Update("Updated", "new bio");
        Assert.Equal(3, profile.ContentVersion);
        Assert.Equal("Updated", profile.GetContent().DisplayName);
        Assert.Equal("new bio", profile.GetContent().Bio);
        Assert.Equal("A quiet corner", profile.GetContent().Tagline);
    }

    [Fact]
    public void SerializedContentIsDeterministic()
    {
        Assert.Equal(Content().Serialize(), ProfileContent.Parse(Content().Serialize()).Serialize());
    }
}
