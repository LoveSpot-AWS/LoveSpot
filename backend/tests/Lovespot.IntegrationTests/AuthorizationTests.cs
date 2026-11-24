using Lovespot.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Lovespot.IntegrationTests;

/// <summary>
/// Ma trận phân quyền (docs/authorization-matrix.md): mọi endpoint của API đang chạy × 10 kiểu tài khoản.
/// Danh sách endpoint lấy từ EndpointDataSource, nên endpoint mới tự được kiểm; endpoint không khai báo quyền thì test fail.
/// Thân request là "[]" (sai kiểu): endpoint có thân dừng ở bước kiểm dữ liệu ngay sau phân quyền, không ghi gì.
/// Chặn ở lớp API (policy) phải trả 401/403. Chặn theo vai trò ở Business được kiểm bằng dữ liệu hợp lệ ở RoleGuardTests.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AuthorizationMatrixTests(ApiFixture fixture)
{
    private static readonly string[] Personas = ["G", "N", "M", "S", "ST", "AD", "SU", "BA", "DE", "CP"];

    private static readonly HashSet<string> AuthCodes =
        ["AUTH_FORBIDDEN", "ACC_PROFILE_REQUIRED", "ACC_DEACTIVATED", "ACC_RESTRICTED", "ACC_CONSENT_REQUIRED", "ACC_DISABLED"];

    /// <summary>Kiểu tài khoản qua được từng policy của lớp API.</summary>
    private static readonly Dictionary<string, string[]> PolicyAllows = new()
    {
        ["Anonymous"] = Personas,
        ["SignedIn"] = ["N", "M", "S", "ST", "AD", "SU", "BA", "DE", "CP"],
        ["AccountReadableConsentPending"] = ["M", "S", "ST", "AD", "SU", "BA", "CP"],
        ["AccountReadable"] = ["M", "S", "ST", "AD", "SU", "BA"],
        ["Default"] = ["M", "S", "ST", "AD"],
        // BR-AI-01, BR-AI-19: Guest không gửi token, hoặc tài khoản active như Default.
        ["GuestOrActiveAccount"] = ["G", "M", "S", "ST", "AD"],
        ["StaffOrAdmin"] = ["ST", "AD"],
        ["AdminOnly"] = ["AD"],
        ["ShopOnly"] = ["S"],
    };

    private sealed record Endpoint(string Verb, string Path, string Policy);

    private static IReadOnlyList<Endpoint> Endpoints(ApiFixture fixture) =>
        fixture.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("api/") == true || e.RoutePattern.RawText?.StartsWith("/api/") == true)
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(verb =>
            {
                var policy = e.Metadata.GetMetadata<IAllowAnonymous>() is not null ? "Anonymous"
                    : e.Metadata.GetOrderedMetadata<IAuthorizeData>().LastOrDefault() is { } a ? a.Policy ?? "Default"
                    : "None";
                return new Endpoint(verb, "/" + e.RoutePattern.RawText!.TrimStart('/'), policy);
            }))
            .ToList();

    [Fact]
    public void Every_endpoint_declares_authorization()
    {
        var missing = Endpoints(fixture).Where(e => e.Policy == "None").Select(e => $"{e.Verb} {e.Path}").ToList();
        Assert.True(missing.Count == 0, "Endpoint chưa khai báo [Authorize]/[AllowAnonymous]: " + string.Join(", ", missing));
    }

    [Fact]
    public async Task Api_layer_matrix_matches_policies()
    {
        var api = new ApiClient(fixture);
        var tokens = await PersonasAsync(api);
        var target = await api.Member("mx-target", female: true);
        var ids = new Dictionary<string, string>
        {
            ["userId"] = target.Id.ToString(),
            ["id"] = "00000000-0000-0000-0000-0000000000b3",
            ["itemId"] = "00000000-0000-0000-0000-0000000000b4",
        };

        // Gọi sau cùng vì đổi trạng thái chính người gọi. sign-in cuối cùng: đăng nhập lại mở tài khoản tự khóa, gọi trước thì
        // DE thành active và không còn kiểm được revoke, delete với tài khoản tự khóa.
        static int Last(Endpoint e) => e.Path switch
        {
            "/api/me/consents/revoke" or "/api/me/delete" => 1,
            "/api/me/sign-in" => 2,
            _ => 0,
        };
        var endpoints = Endpoints(fixture)
            .Where(e => !e.Path.StartsWith("/api/dev/") && e.Path != "/api/billing/gateway/ipn")
            .OrderBy(Last).ToList();
        Assert.True(endpoints.Count > 170, $"Chỉ thấy {endpoints.Count} endpoint");

        var failures = new List<string>();
        foreach (var e in endpoints)
        {
            var path = System.Text.RegularExpressions.Regex.Replace(e.Path, @"\{(\w+)(:\w+)?\}", m => m.Groups[2].Value switch
            {
                ":int" => "999999",
                ":long" => "999999999",
                ":guid" => ids.GetValueOrDefault(m.Groups[1].Value, ids["id"]),
                _ => "abc.def",
            });
            var allowed = PolicyAllows[e.Policy];
            foreach (var p in Personas)
            {
                var body = e.Verb is "POST" or "PUT" or "PATCH" ? "[]" : null;
                var r = await api.Send(new HttpMethod(e.Verb), path, tokens[p], rawJson: body);
                var deniedByApi = r.Status == 401 || (r.Status == 403 && AuthCodes.Contains(r.Code ?? ""));
                if (allowed.Contains(p) && deniedByApi)
                {
                    failures.Add($"{e.Verb} {e.Path} [{e.Policy}] {p}: bị chặn {r.Status} {r.Code} dù policy cho phép");
                }
                else if (!allowed.Contains(p) && !deniedByApi)
                {
                    failures.Add($"{e.Verb} {e.Path} [{e.Policy}] {p}: không bị chặn ({r.Status} {r.Code})");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>10 kiểu tài khoản: G Guest, N chưa hoàn tất hồ sơ, M, S Shop đã duyệt, ST, AD, SU bị khóa, BA bị ban, DE tự khóa, CP chưa đồng ý phiên bản chính sách hiện hành.</summary>
    private static async Task<Dictionary<string, string?>> PersonasAsync(ApiClient api)
    {
        var staff = await api.Staff();
        var admin = await api.Admin();
        var su = await api.Member("mx-su");
        var ba = await api.Member("mx-ba");
        var de = await api.Member("mx-de");
        var cp = await api.Member("mx-cp");
        var violation = await ApiFixture.ScalarAsync<int>("select id from violation_types order by id limit 1");
        (await api.Post($"/api/admin/users/{su.Id}/sanctions", admin.Token, new { violationTypeId = violation, type = "suspend", durationDays = 3, reason = "test" })).Ok();
        (await api.Post($"/api/admin/users/{ba.Id}/sanctions", admin.Token, new { violationTypeId = violation, type = "ban", reason = "test" })).Ok();
        (await api.Post("/api/me/deactivate", de.Token, new { cancelUpcomingBookings = false })).Ok();
        await ApiFixture.ExecuteAsync("update consents set policy_version = 'old-version' where user_id = @u", ("u", cp.Id));
        return new()
        {
            ["G"] = null,
            ["N"] = await api.Token(ApiClient.Run("mx-n")),
            ["M"] = (await api.Member("mx-m")).Token,
            ["S"] = (await api.Shop("mx-s")).Owner.Token,
            ["ST"] = staff.Token,
            ["AD"] = admin.Token,
            ["SU"] = su.Token,
            ["BA"] = ba.Token,
            ["DE"] = de.Token,
            ["CP"] = cp.Token,
        };
    }
}
