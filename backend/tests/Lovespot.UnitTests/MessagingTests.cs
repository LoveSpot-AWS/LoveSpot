using Lovespot.Business.Messaging;

namespace Lovespot.UnitTests;

public class SendMessageValidationTests
{
    private readonly SendMessageRequestValidator _validator = new();

    [Theory]
    [InlineData("Chào", true)]
    [InlineData("   Chào   ", true)]  // BR-MSG-13: tính độ dài sau khi bỏ khoảng trắng đầu cuối
    [InlineData("", false)]
    [InlineData("    ", false)]
    [InlineData(null, false)]
    public void BR_MSG_13_text_only_1_to_2000(string? content, bool valid) =>
        Assert.Equal(valid, _validator.Validate(new SendMessageRequest(content)).IsValid);

    [Fact]
    public void BR_MSG_13_limit_counts_trimmed_length()
    {
        Assert.True(_validator.Validate(new SendMessageRequest("  " + new string('a', 2000) + "  ")).IsValid);
        Assert.False(_validator.Validate(new SendMessageRequest(new string('a', 2001))).IsValid);
    }

    [Fact]
    public void Page_size_is_bounded()
    {
        Assert.False(new ListMessagesQueryValidator().Validate(new ListMessagesQuery(Limit: 101)).IsValid);
        Assert.False(new ListConversationsQueryValidator().Validate(new ListConversationsQuery(Limit: 0)).IsValid);
    }
}
