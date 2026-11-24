using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Lovespot.IntegrationTests.Infrastructure;

/// <summary>Kết quả một lần gọi API: mã HTTP, thân JSON (nếu có) và mã lỗi nghiệp vụ "code" của ProblemDetails.</summary>
public sealed record Res(int Status, JsonElement Body)
{
    public string? Code => Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty("code", out var c) ? c.GetString() : null;

    public JsonElement this[string name] => Body.GetProperty(name);

    public string Id => Body.GetProperty("id").ToString();

    public Res Ok()
    {
        Assert.True(Status is >= 200 and < 300, $"Mong đợi 2xx, nhận {Status}: {Body}");
        return this;
    }

    /// <summary>Lỗi 4xx với đúng mã nghiệp vụ.</summary>
    public Res FailsWith(string code)
    {
        Assert.True(Status is >= 400 and < 500 && Code == code, $"Mong đợi 4xx {code}, nhận {Status} {Code}: {Body}");
        return this;
    }

    /// <summary>Lỗi đúng mã HTTP và mã nghiệp vụ.</summary>
    public Res Fails(int status, string? code = null)
    {
        Assert.True(Status == status && (code is null || Code == code), $"Mong đợi {status} {code}, nhận {Status} {Code}: {Body}");
        return this;
    }
}

/// <summary>Một tài khoản dùng trong test: token đăng nhập dev, id trong bảng users, sub.</summary>
public sealed record Who(string Token, Guid Id, string Sub, string Email);

/// <summary>Gọi API như web gọi: JSON, token Bearer. Các hàm tạo nhanh tài khoản ở từng trạng thái.</summary>
public sealed class ApiClient(ApiFixture fixture)
{
    private readonly HttpClient _http = fixture.CreateClient();
    private static int _seq;

    /// <summary>Tiền tố không trùng cho dữ liệu của một test.</summary>
    public static string Run(string name) => $"{name}-{Interlocked.Increment(ref _seq)}-{Guid.NewGuid():N}"[..(name.Length + 14)];

    public ApiFixture Fixture => fixture;

    /// <summary>IP giả của người gọi (header X-Test-Client-Ip), dùng cho Guest (BR-AI-19). Null: không có IP.</summary>
    public string? ClientIp { get; init; }

    public async Task<Res> Send(HttpMethod method, string path, string? token = null, object? body = null, string? rawJson = null)
    {
        using var req = new HttpRequestMessage(method, path);
        if (ClientIp is not null)
        {
            req.Headers.Add("X-Test-Client-Ip", ClientIp);
        }

        if (token is not null)
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (rawJson is not null)
        {
            req.Content = new StringContent(rawJson, Encoding.UTF8, "application/json");
        }
        else if (body is not null)
        {
            req.Content = JsonContent.Create(body);
        }

        using var resp = await _http.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        var json = string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
        return new Res((int)resp.StatusCode, json);
    }

    public Task<Res> Get(string path, string? token = null) => Send(HttpMethod.Get, path, token);
    public Task<Res> Post(string path, string? token = null, object? body = null) => Send(HttpMethod.Post, path, token, body ?? new { });
    public Task<Res> Put(string path, string? token = null, object? body = null) => Send(HttpMethod.Put, path, token, body);
    public Task<Res> Patch(string path, string? token = null, object? body = null) => Send(HttpMethod.Patch, path, token, body ?? new { });
    public Task<Res> Delete(string path, string? token = null) => Send(HttpMethod.Delete, path, token);

    public async Task<string> Token(string sub, string? email = null) =>
        (await Post("/api/dev/token", body: new { sub, email = email ?? $"{sub}@test.lovespot" })).Ok()["accessToken"].GetString()!;

    public async Task<Who> Admin() => new(await Token("dev-admin", "admin@lovespot.local"), Guid.Parse("00000000-0000-0000-0000-000000000001"), "dev-admin", "admin@lovespot.local");

    public async Task<Who> Staff() => new(await Token("dev-staff", "staff@lovespot.local"), Guid.Parse("00000000-0000-0000-0000-000000000002"), "dev-staff", "staff@lovespot.local");

    private static int? _gender1, _gender2;

    public async Task<(int G1, int G2)> Genders()
    {
        if (_gender1 is null)
        {
            var g = (await Get("/api/genders")).Ok().Body;
            _gender1 = g[0].GetProperty("id").GetInt32();
            _gender2 = g[1].GetProperty("id").GetInt32();
        }

        return (_gender1.Value, _gender2!.Value);
    }

    /// <summary>Member đã hoàn tất hồ sơ, đồng ý chính sách dev-1. <paramref name="female"/> đổi giới tính để ghép đôi với nhau.</summary>
    /// <summary>
    /// BR-MOD-21: Staff chỉ xử phạt khi xử lý báo cáo. Một Member mới báo cáo tài khoản <paramref name="userId"/>, rồi
    /// <paramref name="handler"/> xử lý báo cáo kèm xử phạt <paramref name="sanction"/>. Kết quả là chi tiết báo cáo; xử phạt vừa
    /// tạo ở <see cref="SanctionId"/>.
    /// </summary>
    public async Task<Res> SanctionViaReport(Who handler, Guid userId, object sanction)
    {
        var reporter = await Member("rep");
        var report = (await Post("/api/reports", reporter.Token, new { targetType = "user", targetId = userId, reason = "Báo cáo thử" })).Ok().Id;
        return await Post($"/api/admin/reports/{report}/resolve", handler.Token, new { note = "Đã xử lý", hideContent = false, sanction });
    }

    /// <summary>Id xử phạt tạo từ báo cáo (kết quả của <see cref="SanctionViaReport"/>).</summary>
    public static string SanctionId(Res resolved) => resolved["sanctions"][0].GetProperty("id").GetString()!;

    public async Task<Who> Member(string name, bool female = false, string? email = null, DateOnly? birthDate = null, int[]? interestIds = null)
    {
        var sub = Run(name);
        email ??= $"{sub}@test.lovespot";
        var token = await Token(sub, email);
        var (g1, g2) = await Genders();
        var r = (await Post("/api/me/profile", token, new
        {
            fullName = $"T {name}",
            birthDate = (birthDate ?? new DateOnly(2000, 1, 1)).ToString("yyyy-MM-dd"),
            genderId = female ? g2 : g1,
            seekingGenderIds = new[] { female ? g1 : g2 },
            interestTagIds = interestIds,
            policyVersion = "dev-1",
        })).Ok();
        return new Who(token, Guid.Parse(r.Id), sub, email);
    }

    /// <summary>Địa điểm active do Staff duyệt từ một đề xuất của <paramref name="proposer"/>.</summary>
    public async Task<Guid> Place(Who proposer, string name, decimal lat = 10.7m, decimal lng = 106.7m)
    {
        var staff = await Staff();
        var category = await ApiFixture.ScalarAsync<int>("select id from categories order by id limit 1");
        var id = (await Post("/api/place-proposals", proposer.Token, new { name, address = "1 Lê Lợi", lat, lng, categoryId = category })).Ok().Id;
        (await Post($"/api/admin/place-proposals/{id}/approve", staff.Token)).Ok();
        return Guid.Parse(id);
    }

    /// <summary>Tài khoản Shop đã được Admin duyệt, nhận quản lý một địa điểm mới.</summary>
    public async Task<(Who Owner, Guid ShopId, Guid PlaceId)> Shop(string name, bool deposit = false)
    {
        var sub = Run(name);
        var email = $"{sub}@test.lovespot";
        var token = await Token(sub, email);
        var account = (await Post("/api/shop/account", token, new { fullName = $"T chủ {name}", policyVersion = "dev-1" })).Ok();
        var owner = new Who(token, Guid.Parse(account["userId"].GetString()!), sub, email);
        var place = await Place(owner, $"Quán {name}");
        var shopId = (await Post("/api/shop/registration", token, new { placeId = place, businessName = $"Quán {name}", licenseNo = "GP-1" })).Ok().Id;
        (await Post($"/api/admin/shops/{shopId}/approve", (await Admin()).Token)).Ok();
        if (deposit)
        {
            (await Put("/api/shop/deposit", token, new { depositRequired = true, depositType = "per_booking", depositAmount = 50000 })).Ok();
        }

        return (owner, Guid.Parse(shopId), place);
    }

    /// <summary>Hai Member đã match (cùng thích nhau).</summary>
    public async Task<(Who A, Who B, Guid MatchId)> Matched(string name)
    {
        var a = await Member(name + "-a");
        var b = await Member(name + "-b", female: true);
        (await Post("/api/matching/swipes", a.Token, new { toUserId = b.Id, action = "like" })).Ok();
        var r = (await Post("/api/matching/swipes", b.Token, new { toUserId = a.Id, action = "like" })).Ok();
        var matchId = await ApiFixture.ScalarAsync<Guid>(
            "select id from matches where (user1_id=@a and user2_id=@b) or (user1_id=@b and user2_id=@a)", ("a", a.Id), ("b", b.Id));
        return (a, b, matchId);
    }

    /// <summary>Hai Member đang là Couple.</summary>
    public async Task<(Who A, Who B, Guid CoupleId)> Couple(string name)
    {
        var (a, b, _) = await Matched(name);
        var invite = (await Post("/api/couples/invitations", a.Token, new { userId = b.Id })).Ok().Id;
        (await Post($"/api/couples/invitations/{invite}/accept", b.Token)).Ok();
        return (a, b, Guid.Parse(invite));
    }

    public static string At(TimeSpan fromNow) => DateTime.UtcNow.Add(fromNow).ToString("O");

    public static async Task<int> Count(string sql, params (string, object)[] args) =>
        (int)(await ApiFixture.ScalarAsync<long>(sql, args));
}
