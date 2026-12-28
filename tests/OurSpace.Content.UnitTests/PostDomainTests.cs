using OurSpace.Content.Application;
using OurSpace.Content.Domain;
using Xunit;

namespace OurSpace.Content.UnitTests;

public sealed class PostDomainTests
{
    [Fact]
    public void PostNormalizesTextValidatesLimitsAndVersionsEdits()
    {
        var author = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var post = Post.Create(Guid.NewGuid(), author, "  Title  ", "  Line 1\r\nLine 2  ", PostAudience.Public, now);
        Assert.Equal("Title", post.Title);
        Assert.Equal("Line 1\nLine 2", post.Body);
        Assert.Equal(1, post.Version);
        Assert.Equal(PostStatus.Active, post.Status);
        Assert.Null(post.EditedAt);

        Assert.False(post.Update("Title", "Line 1\nLine 2", PostAudience.Public, now.AddMinutes(1)));
        Assert.Equal(1, post.Version);
        Assert.Null(post.EditedAt);

        Assert.True(post.Update(null, "Updated body", PostAudience.Friends, now.AddMinutes(2)));
        Assert.Equal(2, post.Version);
        Assert.Null(post.Title);
        Assert.Equal(PostAudience.Friends, post.Audience);
        Assert.Equal(now.AddMinutes(2), post.EditedAt);

        Assert.True(post.Delete(now.AddMinutes(3)));
        Assert.Equal(PostStatus.Deleted, post.Status);
        Assert.Equal(3, post.Version);
        Assert.Equal(now.AddMinutes(3), post.DeletedAt);
        Assert.False(post.Delete(now.AddMinutes(4)));
        Assert.Equal(3, post.Version);
        Assert.Throws<PostConflictException>(() => post.Update(null, "Too late", PostAudience.Public, now));
    }

    [Fact]
    public void PostRejectsInvalidTextAudienceAndIDs()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Throws<PostValidationException>(() => Post.Create(Guid.Empty, Guid.NewGuid(), null, "body", PostAudience.Public, now));
        Assert.Throws<PostValidationException>(() => Post.Create(Guid.NewGuid(), Guid.Empty, null, "body", PostAudience.Public, now));
        Assert.Throws<PostValidationException>(() => Post.Create(Guid.NewGuid(), Guid.NewGuid(), null, "   ", PostAudience.Public, now));
        Assert.Throws<PostValidationException>(() => Post.Create(Guid.NewGuid(), Guid.NewGuid(), new string('t', 121), "body", PostAudience.Public, now));
        Assert.Throws<PostValidationException>(() => Post.Create(Guid.NewGuid(), Guid.NewGuid(), "bad\ntitle", "body", PostAudience.Public, now));
        Assert.Throws<PostValidationException>(() => Post.Create(Guid.NewGuid(), Guid.NewGuid(), null, new string('b', 2001), PostAudience.Public, now));
        Assert.Throws<PostValidationException>(() => Post.Create(Guid.NewGuid(), Guid.NewGuid(), null, "bad\u0001body", PostAudience.Public, now));
        Assert.False(PostRules.TryParseAudience("followers", out _));
        Assert.True(PostRules.TryParseAudience("friends", out var audience));
        Assert.Equal(PostAudience.Friends, audience);
    }

    [Fact]
    public void CursorRoundTripsAndRejectsMalformedTokens()
    {
        var cursor = new PostCursor(new DateTimeOffset(2026, 12, 28, 12, 34, 56, 789, TimeSpan.Zero), Guid.NewGuid());
        var decoded = PostCursor.Decode(PostCursor.Encode(cursor));
        Assert.Equal(cursor, decoded);
        Assert.Throws<InvalidCursorException>(() => PostCursor.Decode(null));
        Assert.Throws<InvalidCursorException>(() => PostCursor.Decode("not-a-cursor"));
        Assert.Throws<InvalidCursorException>(() => PostCursor.Decode(new string('a', 200)));
    }
}
