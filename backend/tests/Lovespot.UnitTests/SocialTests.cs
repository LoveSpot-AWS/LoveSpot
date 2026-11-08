using Lovespot.Business.Social;
using Lovespot.DataAccess.Entities;

namespace Lovespot.UnitTests;

public class CreatePostValidationTests
{
    private static readonly Guid Place = Guid.NewGuid();
    private readonly CreatePostRequestValidator _validator = new();

    private bool Valid(string type, int? rating = null, Guid? place = null, Guid? original = null, string? content = "x",
        IReadOnlyList<string>? images = null) =>
        _validator.Validate(new CreatePostRequest(type, content, rating, place, original, images, null)).IsValid;

    [Fact]
    public void BR_SOC_02_review_needs_place_and_1_to_5_stars()
    {
        Assert.True(Valid("review", 5, Place));
        Assert.False(Valid("review", null, Place));
        Assert.False(Valid("review", 0, Place));
        Assert.False(Valid("review", 6, Place));
        Assert.False(Valid("review", 4));
    }

    [Fact]
    public void BR_SOC_02_only_review_has_rating()
    {
        Assert.True(Valid("recommend", null, Place));
        Assert.False(Valid("recommend", 4, Place));
        Assert.False(Valid("shop_intro", 5));
    }

    [Fact]
    public void Post_needs_content_or_image()
    {
        Assert.False(Valid("recommend", null, Place, content: "  "));
        Assert.True(Valid("recommend", null, Place, content: null, images: ["https://e.com/a.jpg"]));
    }

    [Fact]
    public void BR_SOC_04_repost_has_original_and_no_images()
    {
        Assert.True(Valid("repost", original: Guid.NewGuid(), content: null));
        Assert.False(Valid("repost", content: "x"));
        Assert.False(Valid("repost", original: Guid.NewGuid(), images: ["https://e.com/a.jpg"]));
        Assert.False(Valid("recommend", null, Place, original: Guid.NewGuid()));
    }

    [Fact]
    public void Limits_images_and_mentions()
    {
        var eleven = Enumerable.Range(1, 11).Select(i => $"https://e.com/{i}.jpg").ToList();
        Assert.False(Valid("recommend", null, Place, images: eleven));

        var mentions = new MentionsRequest(Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()).ToList(), null);
        Assert.False(_validator.Validate(new CreatePostRequest("recommend", "x", null, Place, null, null, mentions)).IsValid);
    }

    [Fact]
    public void Unknown_type_is_rejected() => Assert.False(Valid("story"));
}

public class CommentValidationTests
{
    [Theory]
    [InlineData("Ngon", true)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void Comment_is_1_to_2000_chars(string? content, bool valid) =>
        Assert.Equal(valid, new CreateCommentRequestValidator().Validate(new CreateCommentRequest(content, null, null)).IsValid);
}

public class SocialVisibilityTests
{
    [Fact]
    public void BR_SOC_12_suspended_visible_banned_and_deactivated_hidden()
    {
        Assert.Contains(UserStatus.Active, SocialAccess.VisibleAuthorStatuses);
        Assert.Contains(UserStatus.Suspended, SocialAccess.VisibleAuthorStatuses);
        Assert.DoesNotContain(UserStatus.Banned, SocialAccess.VisibleAuthorStatuses);
        Assert.DoesNotContain(UserStatus.Deactivated, SocialAccess.VisibleAuthorStatuses);
    }
}
