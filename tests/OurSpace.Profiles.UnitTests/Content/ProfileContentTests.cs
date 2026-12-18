using OurSpace.Profiles.Domain;
using Xunit;

namespace OurSpace.Profiles.UnitTests;

public sealed class ProfileContentTests
{
    private static ProfileContent Content(params ProfileContentLink[] links) =>
        new("profile-data-v2", "Alex", string.Empty, string.Empty, "Bio", [], [], [], links);

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("http://example.com/")]
    [InlineData("https://user:pass@example.com/")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://[::1]/")]
    [InlineData("https://localhost/")]
    [InlineData("https://printer.local/")]
    [InlineData("https://example.com/a b")]
    public void ExternalLinksRejectUnsafeDestinations(string url)
    {
        Assert.Throws<ProfileValidationException>(
            () => Content(new ProfileContentLink("bad", "Bad", url)).Normalize());
    }

    [Fact]
    public void ExternalLinksNormalizeToPunycodeAndCanonicalScheme()
    {
        var normalized = Content(
            new ProfileContentLink("blog", "Blog", "HTTPS://MÜNICH.example:443/notes"))
            .Normalize();

        var link = Assert.Single(normalized.Links!);
        Assert.Equal("https://xn--mnich-kva.example/notes", link.Url);
    }

    [Fact]
    public void AvatarRequiresAnAssetIdAndAltText()
    {
        var valid = new ProfileContent(
            "profile-data-v2", "Alex", string.Empty, string.Empty, "Bio", [], [], [], [],
            new ProfileContentAvatar(new string('a', 32), "Portrait"));
        valid.Validate();

        Assert.Throws<ProfileValidationException>(() => new ProfileContent(
            "profile-data-v2", "Alex", string.Empty, string.Empty, "Bio", [], [], [], [],
            new ProfileContentAvatar("not-an-asset", "Portrait")).Validate());

        Assert.Throws<ProfileValidationException>(() => new ProfileContent(
            "profile-data-v2", "Alex", string.Empty, string.Empty, "Bio", [], [], [], [],
            new ProfileContentAvatar(new string('a', 32), string.Empty)).Validate());
    }

    [Fact]
    public void MissingLinksAreTreatedAsAnEmptyCollection()
    {
        var normalized = new ProfileContent(
            "profile-data-v2", "Alex", string.Empty, string.Empty, "Bio", [], [], []).Normalize();

        Assert.Empty(normalized.Links!);
        normalized.Validate();
    }
}
