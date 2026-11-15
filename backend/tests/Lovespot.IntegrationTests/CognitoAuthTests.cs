using System.Security.Cryptography;
using Lovespot.IntegrationTests.Infrastructure;
using Microsoft.IdentityModel.Tokens;

namespace Lovespot.IntegrationTests;

/// <summary>
/// API ở chế độ Cognito (deploy/cognito-setup.md): chỉ nhận ID token của đúng pool và app client; dòng users tạo ở lần hoàn tất
/// hồ sơ đầu tiên theo sub (BR-ACC-14); đăng nhập Dev, Demo tắt. Token ký bằng khóa test, không gọi Cognito thật.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CognitoAuthTests(ApiFixture fixture) : IDisposable
{
    private readonly CognitoApiFactory _factory = new();
    private readonly ApiClient _dev = new(fixture);

    public void Dispose() => _factory.Dispose();

    private async Task<Res> Send(HttpMethod method, string path, string? token = null, object? body = null)
    {
        using var client = _factory.CreateClient();
        using var req = new HttpRequestMessage(method, path);
        if (token is not null)
        {
            req.Headers.Authorization = new("Bearer", token);
        }

        if (body is not null)
        {
            req.Content = System.Net.Http.Json.JsonContent.Create(body);
        }

        using var resp = await client.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        return new Res((int)resp.StatusCode, string.IsNullOrWhiteSpace(text) ? default : System.Text.Json.JsonDocument.Parse(text).RootElement.Clone());
    }

    private static (string Sub, string Email) NewIdentity()
    {
        var sub = Guid.NewGuid().ToString();
        return (sub, $"cognito-{sub[..8]}@test.lovespot");
    }

    [Fact]
    public async Task Auth_config_reports_cognito_pool_and_client()
    {
        var config = (await Send(HttpMethod.Get, "/api/auth/config")).Ok();

        Assert.Equal(("cognito", false, CognitoApiFactory.Region, CognitoApiFactory.UserPoolId, CognitoApiFactory.ClientId), (
            config["mode"].GetString(), config["demo"].GetBoolean(), config["region"].GetString(),
            config["userPoolId"].GetString(), config["clientId"].GetString()));
        Assert.Equal("dev", (await _dev.Get("/api/auth/config")).Ok()["mode"].GetString());
    }

    /// <summary>BR-ACC-14, BR-ACC-13: ID token hợp lệ; chưa có dòng users thì sign-in báo chưa có hồ sơ; hoàn tất hồ sơ tạo users theo sub, email lấy từ token.</summary>
    [Fact]
    public async Task Valid_id_token_creates_user_by_sub_on_profile_completion()
    {
        var (sub, email) = NewIdentity();
        var token = CognitoApiFactory.Token(sub, email);

        Assert.False((await Send(HttpMethod.Post, "/api/me/sign-in", token)).Ok()["profileCompleted"].GetBoolean());
        var (g1, g2) = await _dev.Genders();
        var tooYoung = await Send(HttpMethod.Post, "/api/me/profile", token, new
        {
            fullName = "T Cognito", birthDate = DateTime.UtcNow.AddYears(-17).ToString("yyyy-MM-dd"), genderId = g1,
            seekingGenderIds = new[] { g2 }, policyVersion = "dev-1",
        });
        tooYoung.FailsWith("ACC_UNDERAGE");
        (await Send(HttpMethod.Post, "/api/me/profile", token, new
        {
            fullName = "T Cognito", birthDate = "2000-01-01", genderId = g1, seekingGenderIds = new[] { g2 }, policyVersion = "dev-1",
        })).Ok();

        var me = (await Send(HttpMethod.Get, "/api/me", token)).Ok();
        Assert.Equal(email, me["email"].GetString());
        Assert.Equal(1, await ApiClient.Count("select count(*) from users where cognito_sub = @s and email = @e", ("s", sub), ("e", email)));
        Assert.True((await Send(HttpMethod.Post, "/api/me/sign-in", token)).Ok()["profileCompleted"].GetBoolean());
    }

    /// <summary>Sai issuer, sai aud, access token thay ID token, hết hạn, sai chữ ký, thiếu chữ ký: 401.</summary>
    [Fact]
    public async Task Invalid_tokens_get_401()
    {
        var (sub, email) = NewIdentity();
        var bad = new Dictionary<string, string>
        {
            ["sai issuer"] = CognitoApiFactory.Token(sub, email, issuer: "https://cognito-idp.ap-southeast-1.amazonaws.com/ap-southeast-1_OtherPool"),
            ["sai aud"] = CognitoApiFactory.Token(sub, email, audience: "other-client"),
            ["access token"] = CognitoApiFactory.Token(sub, email, tokenUse: "access", audience: null),
            ["access token có aud"] = CognitoApiFactory.Token(sub, email, tokenUse: "access"),
            ["hết hạn"] = CognitoApiFactory.Token(sub, email, expiresIn: TimeSpan.FromMinutes(-5)),
            ["khóa khác"] = CognitoApiFactory.Token(sub, email, key: new RsaSecurityKey(RSA.Create(2048)) { KeyId = "pool-key" }),
            ["token dev"] = await _dev.Token("cognito-dev-sub"),
        };

        foreach (var (name, token) in bad)
        {
            var r = await Send(HttpMethod.Post, "/api/me/sign-in", token);
            Assert.True(r.Status == 401, $"{name}: mong đợi 401, nhận {r.Status}");
        }

        var unsigned = CognitoApiFactory.Token(sub, email);
        Assert.Equal(401, (await Send(HttpMethod.Post, "/api/me/sign-in", unsigned[..(unsigned.LastIndexOf('.') + 1)])).Status);
    }

    /// <summary>Chế độ Cognito tắt đăng nhập bằng token tự ký (Dev) và bằng mã truy cập (Demo).</summary>
    [Fact]
    public async Task Dev_and_demo_login_are_off_in_cognito_mode()
    {
        Assert.Equal(404, (await Send(HttpMethod.Post, "/api/dev/token", body: new { sub = "x", email = "x@test.lovespot" })).Status);
        Assert.Equal(404, (await Send(HttpMethod.Post, "/api/demo/token", body: new { email = "x@test.lovespot", accessCode = "123456789012" })).Status);
    }
}
