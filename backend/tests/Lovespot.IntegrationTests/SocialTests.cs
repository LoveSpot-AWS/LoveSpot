using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Follow và reaction gửi trùng, gửi đồng thời. Chuyển từ script e2e Social, Relationships.</summary>
[Collection(ApiCollection.Name)]
public sealed class SocialTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    /// <summary>Follow 5 lần cùng lúc rồi follow lại: một dòng follows, một thông báo follow.</summary>
    [Fact]
    public async Task BR_MAT_28_concurrent_follow_creates_one_follow_and_one_notification()
    {
        var a = await _api.Member("soc-fol-a");
        var b = await _api.Member("soc-fol-b");

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _api.Put($"/api/follows/users/{b.Id}", a.Token)));
        Assert.All(results, r => r.Ok());
        (await _api.Put($"/api/follows/users/{b.Id}", a.Token)).Ok();

        Assert.Equal(1, await ApiClient.Count(
            "select count(*) from follows where follower_id = @a and following_user_id = @b", ("a", a.Id), ("b", b.Id)));
        Assert.Equal(1, await ApiClient.Count(
            "select count(*) from notifications where recipient_id = @b and actor_id = @a and type = 'follow'", ("a", a.Id), ("b", b.Id)));
        (await _api.Put($"/api/follows/users/{a.Id}", a.Token)).Fails(400, "MAT_CANNOT_FOLLOW_SELF");
    }

    /// <summary>Reaction 5 lần cùng lúc: một dòng; đổi loại thì cập nhật dòng đó.</summary>
    [Fact]
    public async Task BR_SOC_03_one_reaction_per_user_per_post_even_when_concurrent()
    {
        var author = await _api.Member("soc-react-a");
        var reader = await _api.Member("soc-react-b");
        var placeId = await _api.Place(author, "Quán soc-react");
        var post = (await _api.Post("/api/posts", author.Token, new { postType = "recommend", placeId, content = "ngon" })).Ok().Id;
        var love = await ApiFixture.ScalarAsync<int>("select id from reaction_types where code = 'love'");
        var haha = await ApiFixture.ScalarAsync<int>("select id from reaction_types where code = 'haha'");

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            _api.Put($"/api/posts/{post}/reaction", reader.Token, new { reactionTypeId = love })));
        Assert.All(results, r => r.Ok());
        (await _api.Put($"/api/posts/{post}/reaction", reader.Token, new { reactionTypeId = haha })).Ok();

        Assert.Equal(1, await ApiClient.Count(
            "select count(*) from reactions where post_id = @p and user_id = @u", ("p", Guid.Parse(post)), ("u", reader.Id)));
        Assert.Equal(haha, await ApiFixture.ScalarAsync<int>(
            "select reaction_type_id from reactions where post_id = @p and user_id = @u", ("p", Guid.Parse(post)), ("u", reader.Id)));
    }
}
