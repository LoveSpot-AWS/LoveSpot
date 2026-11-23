using System.Text.Json;
using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Quản trị (UC-ADM): tham số vận hành kèm lý do; khôi phục từ nhật ký với năm loại xung đột (BR-ADM-06).</summary>
[Collection(ApiCollection.Name)]
public sealed class AdminTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private static Task<long> LastLog(string table, string recordId, string action = "update") => ApiFixture.ScalarAsync<long>(
        "select max(id) from audit_logs where table_name = @t and record_id = @r and action = @a", ("t", table), ("r", recordId), ("a", action));

    private async Task<Res> Preview(Who admin, long logId, params object[] resolutions) =>
        (await _api.Post($"/api/admin/audit-logs/{logId}/restore/preview", admin.Token, new { resolutions })).Ok();

    private async Task<Res> Restore(Who admin, long logId, Res plan, params object[] resolutions) =>
        await _api.Post($"/api/admin/audit-logs/{logId}/restore", admin.Token,
            new { reason = "Khôi phục thử", planVersion = plan["planVersion"].GetString(), resolutions });

    private static JsonElement Conflict(Res plan, string kind) =>
        plan["conflicts"].EnumerateArray().Single(c => c.GetProperty("kind").GetString() == kind);

    private static object Resolve(JsonElement conflict, string choice, object? value = null) =>
        new { conflictId = conflict.GetProperty("id").GetString(), choice, value };

    // ---------- Tham số vận hành ----------

    /// <summary>
    /// BR-ADM-12, BR-ADM-15: chỉ Admin chỉnh tham số, bắt buộc lý do, giá trị phải hợp lệ (cả cặp tham số BR-BKG-17); chỉnh xong áp
    /// dụng ngay, không cần triển khai lại.
    /// </summary>
    [Fact]
    public async Task BR_ADM_12_BR_ADM_15_settings_need_admin_reason_and_valid_value_and_apply_at_once()
    {
        const string key = "ai.rate_limit_per_minute";
        var admin = await _api.Admin();
        var original = await ApiFixture.ScalarAsync<int>("select (value #>> '{}')::int from system_settings where key = @k", ("k", key));

        Assert.Equal(403, (await _api.Put($"/api/admin/settings/{key}", (await _api.Staff()).Token, new { value = 2, reason = "x" })).Status);
        Assert.Equal(400, (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = 2, reason = " " })).Status);
        (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = 1000, reason = "x" })).FailsWith("ADM_SETTING_INVALID");
        (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = 0, reason = "x" })).FailsWith("ADM_SETTING_INVALID");
        (await _api.Put("/api/admin/settings/ai.guest_daily_quota", admin.Token, new { value = 3, reason = "x" })).FailsWith("ADM_SETTING_NOT_FOUND");
        (await _api.Put("/api/admin/settings/khong.co.key.nay", admin.Token, new { value = 1, reason = "x" })).FailsWith("ADM_SETTING_NOT_FOUND");
        (await _api.Put("/api/admin/settings/bookings.min_lead_minutes", admin.Token, new { value = 1440 * 400, reason = "x" })).FailsWith("ADM_SETTING_INVALID");

        try
        {
            // Hạ giới hạn xuống 1: lần gọi thứ hai trong cùng phút của một IP bị chặn ngay, không cần triển khai lại (BR-AI-02).
            (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = 1, reason = "Thử giới hạn tốc độ" })).Ok();
            await _api.Place(await _api.Member("adm-rate"), "Quán adm-rate");
            var guest = new ApiClient(fixture) { ClientIp = $"198.51.{Random.Shared.Next(1, 255)}.{Random.Shared.Next(1, 255)}" };
            var area = new { minLat = 10.69, maxLat = 10.71, minLng = 106.69, maxLng = 106.71 };
            (await guest.Post("/api/ai/place-suggestions", body: new { area })).Ok();
            (await guest.Post("/api/ai/place-suggestions", body: new { area })).Fails(429, "AI_RATE_LIMITED");
        }
        finally
        {
            (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = original, reason = "Trả lại sau test" })).Ok();
        }
    }

    /// <summary>BR-ADM-15: đổi phiên bản chính sách thì người dùng phải đồng ý lại; chưa đồng ý chỉ vào được màn hình đồng ý.</summary>
    [Fact]
    public async Task BR_ADM_15_new_policy_version_requires_consent_again()
    {
        const string key = "accounts.policy_version";
        var admin = await _api.Admin();
        var m = await _api.Member("adm-policy");
        try
        {
            (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = "dev-2", reason = "Chính sách mới" })).Ok();

            Assert.True((await _api.Post("/api/me/sign-in", m.Token)).Ok()["consentRequired"].GetBoolean());
            (await _api.Get("/api/matches", m.Token)).Fails(403, "ACC_CONSENT_REQUIRED");
            (await _api.Post("/api/me/consents", m.Token, new { policyVersion = "dev-1" })).FailsWith("ACC_POLICY_VERSION_MISMATCH");
            (await _api.Post("/api/me/consents", m.Token, new { policyVersion = "dev-2" })).Ok();
            (await _api.Get("/api/matches", m.Token)).Ok();
        }
        finally
        {
            (await _api.Put($"/api/admin/settings/{key}", admin.Token, new { value = "dev-1", reason = "Trả lại sau test" })).Ok();
        }
    }

    // ---------- Khôi phục: phạm vi ----------

    /// <summary>
    /// BR-ADM-07, BR-ADM-11, BR-ADM-16: không khôi phục Couple, trạng thái tài khoản, việc thêm mới. BR-ADM-05, BR-ADM-08: Staff,
    /// Member không xem trước, không khôi phục.
    /// </summary>
    [Fact]
    public async Task BR_ADM_07_BR_ADM_08_BR_ADM_16_restore_scope()
    {
        var admin = await _api.Admin();
        var (a, _, coupleId) = await _api.Couple("adm-scope");
        (await _api.Post("/api/couple/end", a.Token)).Ok();

        (await _api.Post($"/api/admin/audit-logs/{await LastLog("couples", coupleId.ToString())}/restore/preview", admin.Token, new { }))
            .FailsWith("ADM_NOT_RESTORABLE");
        var insert = await LastLog("users", a.Id.ToString(), "insert");
        (await _api.Post($"/api/admin/audit-logs/{insert}/restore/preview", admin.Token, new { })).FailsWith("ADM_NOT_RESTORABLE");

        // Tự khóa đổi status: khôi phục không đưa status về (BR-ADM-07), cột này nằm trong danh sách không khôi phục.
        (await _api.Post("/api/me/deactivate", a.Token, new { cancelUpcomingBookings = false })).Ok();
        var plan = await Preview(admin, await LastLog("users", a.Id.ToString()));
        Assert.Contains("status", plan["steps"][0].GetProperty("notRestored").EnumerateArray().Select(x => x.GetString()));
        Assert.False(plan["canExecute"].GetBoolean());

        foreach (var who in new[] { await _api.Staff(), await _api.Member("adm-scope-m") })
        {
            Assert.Equal(403, (await _api.Post($"/api/admin/audit-logs/{insert}/restore/preview", who.Token, new { })).Status);
        }
    }

    /// <summary>BR-ADM-10: xóa tài khoản không xóa hay ẩn danh nhật ký của tài khoản đó.</summary>
    [Fact]
    public async Task BR_ADM_10_account_deletion_keeps_audit_logs()
    {
        var m = await _api.Member("adm-del");
        (await _api.Patch("/api/me/profile", m.Token, new { bio = "Dấu vết" })).Ok();
        var before = await ApiClient.Count("select count(*) from audit_logs where table_name = 'users' and record_id = @r", ("r", m.Id.ToString()));

        (await _api.Post("/api/me/delete", m.Token, new { cancelUpcomingBookings = false })).Ok();

        Assert.True(await ApiClient.Count("select count(*) from audit_logs where table_name = 'users' and record_id = @r", ("r", m.Id.ToString())) > before);
        Assert.Equal(1, await ApiClient.Count(
            "select count(*) from audit_logs where table_name = 'users' and record_id = @r and new_data ->> 'bio' = 'Dấu vết'", ("r", m.Id.ToString())));
    }

    // ---------- Khôi phục: năm loại xung đột (BR-ADM-06) ----------

    /// <summary>Đã bị sửa tiếp: chưa chọn thì không chạy được; "giữ hiện tại" thì không còn gì để khôi phục; "khôi phục" thì đưa giá trị cũ về.</summary>
    [Fact]
    public async Task BR_ADM_06_conflict_modified_later()
    {
        var admin = await _api.Admin();
        var m = await _api.Member("adm-later");
        foreach (var bio in new[] { "Gốc", "Lần một", "Lần hai" })
        {
            (await _api.Patch("/api/me/profile", m.Token, new { bio })).Ok();
        }

        var logs = await ApiClient.Count("select count(*) from audit_logs where table_name = 'users' and record_id = @r", ("r", m.Id.ToString()));
        var first = await ApiFixture.ScalarAsync<long>(
            "select id from audit_logs where table_name = 'users' and record_id = @r and new_data ->> 'bio' = 'Lần một'", ("r", m.Id.ToString()));

        var plan = await Preview(admin, first);
        var conflict = Conflict(plan, "modified_later");
        Assert.Equal("bio", conflict.GetProperty("column").GetString());
        Assert.False(plan["canExecute"].GetBoolean());
        (await Restore(admin, first, plan)).FailsWith("ADM_CONFLICT_UNRESOLVED");

        Assert.False((await Preview(admin, first, Resolve(conflict, "keep")))["canExecute"].GetBoolean());

        var resolved = await Preview(admin, first, Resolve(conflict, "restore"));
        Assert.True(resolved["canExecute"].GetBoolean(), resolved.Body.ToString());
        (await Restore(admin, first, resolved, Resolve(conflict, "restore"))).Ok();

        Assert.Equal("Gốc", (await _api.Get("/api/me", m.Token)).Ok()["bio"].GetString());
        Assert.Equal(logs + 1, await ApiClient.Count("select count(*) from audit_logs where table_name = 'users' and record_id = @r", ("r", m.Id.ToString())));
    }

    /// <summary>Trùng giá trị duy nhất: mã reaction cũ đã có loại khác dùng; Admin đặt mã khác thì khôi phục được.</summary>
    [Fact]
    public async Task BR_ADM_06_conflict_unique()
    {
        var admin = await _api.Admin();
        var code = $"u{Random.Shared.Next(100000, 999999)}";
        var id = (await _api.Post("/api/admin/reaction-types", admin.Token, new { code, name = "Thử" })).Ok()["id"].GetInt32();
        await ApiFixture.ExecuteAsync("update reaction_types set code = @c where id = @id", ("c", code + "b"), ("id", id));
        var log = await LastLog("reaction_types", id.ToString());
        (await _api.Post("/api/admin/reaction-types", admin.Token, new { code, name = "Chiếm mã" })).Ok();

        var plan = await Preview(admin, log);
        var conflict = Conflict(plan, "unique");
        Assert.False(plan["canExecute"].GetBoolean());

        var fix = Resolve(conflict, "set_value", new { code = code + "c" });
        var resolved = await Preview(admin, log, fix);
        Assert.True(resolved["canExecute"].GetBoolean(), resolved.Body.ToString());
        (await Restore(admin, log, resolved, fix)).Ok();

        Assert.Equal(code + "c", await ApiFixture.ScalarAsync<string>("select code from reaction_types where id = @id", ("id", id)));
    }

    /// <summary>Thiếu dữ liệu cha: khôi phục bình luận của bài đã xóa mềm; chọn khôi phục luôn bài cha trong cùng lần.</summary>
    [Fact]
    public async Task BR_ADM_06_conflict_parent_missing()
    {
        var admin = await _api.Admin();
        var a = await _api.Member("adm-parent");
        var place = await _api.Place(a, "Quán adm-parent");
        var post = (await _api.Post("/api/posts", a.Token, new { postType = "recommend", placeId = place, content = "bài" })).Ok().Id;
        var comment = (await _api.Post($"/api/posts/{post}/comments", a.Token, new { content = "Bản đầu" })).Ok().Id;
        (await _api.Patch($"/api/comments/{comment}", a.Token, new { content = "Bản sửa" })).Ok();
        var log = await LastLog("comments", comment);
        Assert.Equal(204, (await _api.Delete($"/api/posts/{post}", a.Token)).Status);

        var plan = await Preview(admin, log);
        var conflict = Conflict(plan, "parent_missing");
        Assert.Contains("restore_parent", conflict.GetProperty("options").EnumerateArray().Select(o => o.GetString()));

        var resolutions = new List<object> { Resolve(conflict, "restore_parent") };
        var resolved = await Preview(admin, log, [.. resolutions]);
        // Bước khôi phục bài cha có thể kéo theo xung đột khác (ví dụ cột đã bị sửa tiếp); chọn khôi phục cho tất cả.
        foreach (var c in resolved["conflicts"].EnumerateArray().Where(c => c.GetProperty("resolution").ValueKind == JsonValueKind.Null))
        {
            resolutions.Add(Resolve(c, c.GetProperty("options")[0].GetString()!));
        }

        resolved = await Preview(admin, log, [.. resolutions]);
        Assert.True(resolved["canExecute"].GetBoolean(), resolved.Body.ToString());
        Assert.Equal(2, resolved["steps"].GetArrayLength());
        (await Restore(admin, log, resolved, [.. resolutions])).Ok();

        Assert.Equal("Bản đầu", await ApiFixture.ScalarAsync<string>("select content from comments where id = @id", ("id", Guid.Parse(comment))));
        Assert.Equal(0, await ApiClient.Count("select count(*) from posts where id = @id and deleted_at is not null", ("id", Guid.Parse(post))));
    }

    /// <summary>Mâu thuẫn nghiệp vụ: tác giả đã bị ban vĩnh viễn (BR-SOC-12) thì không khôi phục bài, không có lựa chọn gỡ.</summary>
    [Fact]
    public async Task BR_ADM_06_conflict_business()
    {
        var admin = await _api.Admin();
        var a = await _api.Member("adm-biz");
        var place = await _api.Place(a, "Quán adm-biz");
        var post = (await _api.Post("/api/posts", a.Token, new { postType = "recommend", placeId = place, content = "Bản đầu" })).Ok().Id;
        (await _api.Patch($"/api/posts/{post}", a.Token, new { content = "Bản sửa" })).Ok();
        var log = await LastLog("posts", post);
        var violation = await ApiFixture.ScalarAsync<int>("select id from violation_types order by id limit 1");
        (await _api.Post($"/api/admin/users/{a.Id}/sanctions", admin.Token, new { violationTypeId = violation, type = "ban", reason = "Lừa đảo" })).Ok();

        var plan = await Preview(admin, log);
        var conflict = Conflict(plan, "business");
        Assert.Empty(conflict.GetProperty("options").EnumerateArray());
        Assert.False(plan["canExecute"].GetBoolean());
        (await Restore(admin, log, plan)).FailsWith("ADM_CONFLICT_UNRESOLVED");
        Assert.Equal("Bản sửa", await ApiFixture.ScalarAsync<string>("select content from posts where id = @id", ("id", Guid.Parse(post))));
    }

    /// <summary>
    /// Đổi cấu trúc: dòng nhật ký ghi từ cấu trúc cũ (giá trị enum không còn hợp lệ, cột đã bỏ). Mô phỏng bằng cách chèn một dòng
    /// nhật ký (bảng chỉ cấm sửa, xóa). Cột đã bỏ chỉ cảnh báo; giá trị sai phải đặt lại mới khôi phục được.
    /// </summary>
    [Fact]
    public async Task BR_ADM_06_conflict_schema()
    {
        var admin = await _api.Admin();
        var a = await _api.Member("adm-schema");
        var place = await _api.Place(a, "Quán adm-schema");
        var post = (await _api.Post("/api/posts", a.Token, new { postType = "recommend", placeId = place, content = "Bản đầu" })).Ok().Id;
        (await _api.Patch($"/api/posts/{post}", a.Token, new { content = "Bản sửa" })).Ok();
        var real = await LastLog("posts", post);
        var log = await ApiFixture.ScalarAsync<long>(
            "insert into audit_logs (table_name, record_id, action, old_data, new_data, actor_type) "
            + "select table_name, record_id, action, jsonb_set(old_data, '{post_type}', '\"story\"') || '{\"legacy_note\": \"x\"}', new_data, 'system' "
            + "from audit_logs where id = @id returning id", ("id", real));

        var plan = await Preview(admin, log);
        var conflict = Conflict(plan, "schema");
        Assert.Equal("post_type", conflict.GetProperty("column").GetString());
        Assert.Contains(plan["steps"][0].GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("legacy_note"));
        Assert.False(plan["canExecute"].GetBoolean());

        var fix = Resolve(conflict, "set_value", "recommend");
        var resolved = await Preview(admin, log, fix);
        Assert.True(resolved["canExecute"].GetBoolean(), resolved.Body.ToString());
        (await Restore(admin, log, resolved, fix)).Ok();
        Assert.Equal("Bản đầu", await ApiFixture.ScalarAsync<string>("select content from posts where id = @id", ("id", Guid.Parse(post))));
    }

    /// <summary>BR-ADM-06: có người sửa tiếp trong lúc Admin xem trước thì phải xem trước lại (planVersion cũ bị từ chối).</summary>
    [Fact]
    public async Task BR_ADM_06_stale_plan_must_be_previewed_again()
    {
        var admin = await _api.Admin();
        var m = await _api.Member("adm-stale");
        (await _api.Patch("/api/me/profile", m.Token, new { bio = "Gốc" })).Ok();
        (await _api.Patch("/api/me/profile", m.Token, new { bio = "Mới" })).Ok();
        var log = await LastLog("users", m.Id.ToString());
        var plan = await Preview(admin, log);
        Assert.True(plan["canExecute"].GetBoolean(), plan.Body.ToString());

        (await _api.Patch("/api/me/profile", m.Token, new { fullName = "Tên khác" })).Ok();

        (await Restore(admin, log, plan)).FailsWith("ADM_RESTORE_STALE");
        Assert.Equal("Mới", (await _api.Get("/api/me", m.Token)).Ok()["bio"].GetString());
    }
}
