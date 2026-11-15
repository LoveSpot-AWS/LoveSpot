using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Nhắn tin (UC-MSG): một cuộc trò chuyện mỗi cặp, quyền gửi, thông báo chưa đọc. Chuyển từ script e2e Messaging.</summary>
[Collection(ApiCollection.Name)]
public sealed class MessagingTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private Task<Res> Send(Who who, string conversationId, string content) =>
        _api.Post($"/api/conversations/{conversationId}/messages", who.Token, new { content });

    private static Task<int> UnreadMessageNotifications(Who who) => ApiClient.Count(
        "select count(*) from notifications where recipient_id = @u and type = 'message' and read_at is null", ("u", who.Id));

    [Fact]
    public async Task BR_MSG_01_BR_MSG_02_one_conversation_per_pair_and_needs_match_to_start()
    {
        var a = await _api.Member("msg-pair-a");
        var b = await _api.Member("msg-pair-b", female: true);
        (await _api.Post("/api/conversations/direct", a.Token, new { userId = b.Id })).Fails(403, "MSG_CANNOT_START");

        var (x, y, _) = await _api.Matched("msg-pair");
        var fromX = (await _api.Post("/api/conversations/direct", x.Token, new { userId = y.Id })).Ok().Id;
        var fromY = (await _api.Post("/api/conversations/direct", y.Token, new { userId = x.Id })).Ok().Id;
        Assert.Equal(fromX, fromY);
    }

    /// <summary>5 tin gửi đồng thời: đủ 5 tin, người nhận chỉ có 1 thông báo chưa đọc; đọc xong thì không còn.</summary>
    [Fact]
    public async Task BR_MSG_11_concurrent_messages_create_one_unread_notification()
    {
        var (a, b, _) = await _api.Matched("msg-ntf");
        var cv = (await _api.Post("/api/conversations/direct", a.Token, new { userId = b.Id })).Ok().Id;

        var results = await Task.WhenAll(Enumerable.Range(1, 5).Select(i => Send(a, cv, $"tin {i}")));

        Assert.All(results, r => r.Ok());
        Assert.Equal(5, await ApiClient.Count("select count(*) from messages where conversation_id = @c", ("c", Guid.Parse(cv))));
        Assert.Equal(1, await UnreadMessageNotifications(b));

        (await _api.Post($"/api/conversations/{cv}/read", b.Token)).Ok();
        Assert.Equal(0, await UnreadMessageNotifications(b));
        (await Send(a, cv, "còn đó không?")).Ok();
        Assert.Equal(1, await UnreadMessageNotifications(b));
    }

    [Fact]
    public async Task BR_MSG_03_after_unmatch_history_stays_but_cannot_send()
    {
        var (a, b, matchId) = await _api.Matched("msg-unmatch");
        var cv = (await _api.Post("/api/conversations/direct", a.Token, new { userId = b.Id })).Ok().Id;
        (await Send(a, cv, "chào")).Ok();

        (await _api.Delete($"/api/matches/{matchId}", a.Token)).Ok();

        (await Send(a, cv, "x")).Fails(403, "MSG_CANNOT_SEND");
        var view = (await _api.Get($"/api/conversations/{cv}", a.Token)).Ok();
        Assert.False(view["canSend"].GetBoolean());
        Assert.Equal(1, (await _api.Get($"/api/conversations/{cv}/messages?limit=50", b.Token)).Ok()["items"].GetArrayLength());
    }
}
