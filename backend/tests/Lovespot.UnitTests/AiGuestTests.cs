using System.Net;
using System.Text.Json;
using Lovespot.Api.Auth;
using Lovespot.Business.Admin;
using Lovespot.Business.AiPlans;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Lovespot.UnitTests;

/// <summary>BR-AI-19: IP của Guest chỉ lấy từ X-Forwarded-For khi request đến từ proxy đã khai báo (Caddy).</summary>
public class ClientNetworkTests
{
    private const string Caddy = "172.30.0.10";

    private static IConfiguration Config(params string[] proxies) => new ConfigurationBuilder()
        .AddInMemoryCollection(proxies.Select((p, i) =>
            new KeyValuePair<string, string?>($"{ClientNetwork.KnownProxiesKey}:{i}", p)))
        .Build();

    private static async Task<IPAddress?> ClientIpAsync(IConfiguration config, string peer, string? forwardedFor)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        if (forwardedFor is not null)
        {
            context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        }

        var middleware = new ForwardedHeadersMiddleware(
            _ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(ClientNetwork.BuildOptions(config)));
        await middleware.Invoke(context);
        return context.Connection.RemoteIpAddress;
    }

    [Fact]
    public async Task Request_through_caddy_uses_forwarded_client_ip() =>
        Assert.Equal(IPAddress.Parse("113.161.1.2"), await ClientIpAsync(Config(Caddy), Caddy, "113.161.1.2"));

    [Fact]
    public async Task Header_sent_directly_from_outside_cannot_change_ip() =>
        Assert.Equal(IPAddress.Parse("203.0.113.5"), await ClientIpAsync(Config(Caddy), "203.0.113.5", "1.2.3.4"));

    [Fact]
    public async Task Value_prepended_by_client_is_ignored_only_last_hop_from_caddy_counts() =>
        Assert.Equal(IPAddress.Parse("113.161.1.2"), await ClientIpAsync(Config(Caddy), Caddy, "6.6.6.6, 113.161.1.2"));

    [Fact]
    public async Task Other_container_in_network_is_not_trusted() =>
        Assert.Equal(IPAddress.Parse("172.30.0.3"), await ClientIpAsync(Config(Caddy), "172.30.0.3", "1.2.3.4"));

    [Fact]
    public async Task Without_configured_proxy_only_loopback_is_trusted()
    {
        Assert.Equal(IPAddress.Parse("203.0.113.5"), await ClientIpAsync(Config(), "203.0.113.5", "1.2.3.4"));
        Assert.Equal(IPAddress.Parse("1.2.3.4"), await ClientIpAsync(Config(), "127.0.0.1", "1.2.3.4"));
    }

    [Fact]
    public void Invalid_proxy_address_fails_at_startup() =>
        Assert.Throws<InvalidOperationException>(() => ClientNetwork.BuildOptions(Config("caddy")));
}

public class ClientIpHasherTests
{
    private static HmacClientIpHasher Hasher(string? key) => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [HmacClientIpHasher.ConfigKey] = key })
        .Build());

    private static readonly HmacClientIpHasher Default = Hasher("unit-test-client-ip-key-0123456789abcdef");

    [Fact]
    public void BR_AI_19_hash_is_stable_hex_and_does_not_contain_ip()
    {
        var hash = Default.Hash(IPAddress.Parse("113.161.1.2"));
        Assert.Equal(hash, Default.Hash(IPAddress.Parse("113.161.1.2")));
        Assert.Matches("^[0-9a-f]{64}$", hash);
        Assert.NotEqual(hash, Default.Hash(IPAddress.Parse("113.161.1.3")));
    }

    [Fact]
    public void Ipv4_mapped_to_ipv6_counts_as_same_ip() =>
        Assert.Equal(Default.Hash(IPAddress.Parse("113.161.1.2")), Default.Hash(IPAddress.Parse("::ffff:113.161.1.2")));

    [Fact]
    public void Different_key_gives_different_hash() =>
        Assert.NotEqual(
            Default.Hash(IPAddress.Loopback),
            Hasher("another-client-ip-key-0123456789abcdefgh").Hash(IPAddress.Loopback));

    [Fact]
    public void Missing_or_short_key_is_config_error()
    {
        Assert.Equal("SYS_CONFIG_MISSING", Assert.Throws<AppException>(() => Hasher(null).Hash(IPAddress.Loopback)).Code);
        Assert.Equal("SYS_CONFIG_MISSING", Assert.Throws<AppException>(() => Hasher("short").Hash(IPAddress.Loopback)).Code);
    }
}

public class AiCallerTests
{
    private sealed class User(Guid? id, string? role) : ICurrentUser
    {
        public Guid? UserId => id;
        public string? Role => role;
        public string? Status => role is null ? null : AccountStatuses.Active;
    }

    private sealed class Client(string? ip) : IRequestClient
    {
        public IPAddress? IpAddress => ip is null ? null : IPAddress.Parse(ip);
    }

    private static readonly HmacClientIpHasher Hasher = new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [HmacClientIpHasher.ConfigKey] = "unit-test-client-ip-key-0123456789abcdef" })
        .Build());

    // Kho dữ liệu không dùng tới khi xác định người gọi.
    private static AiAccess Access(Guid? id, string? role, string? ip = "113.161.1.2") =>
        new(new User(id, role), new Client(ip), Hasher, null!, null!);

    [Fact]
    public void BR_AI_01_not_signed_in_is_guest_counted_by_hashed_ip()
    {
        var caller = Access(null, null).ResolveCaller();
        Assert.True(caller.IsGuest);
        Assert.Equal(Hasher.Hash(IPAddress.Parse("113.161.1.2")), caller.ClientIpHash);
    }

    [Fact]
    public void Member_is_counted_by_account_not_ip()
    {
        var id = Guid.NewGuid();
        var caller = Access(id, Roles.Member).ResolveCaller();
        Assert.Equal(id, caller.UserId);
        Assert.Null(caller.ClientIpHash);
    }

    [Theory]
    [InlineData(Roles.Shop, "AI_SHOP_NOT_ALLOWED")]
    [InlineData(Roles.Staff, "AI_MEMBER_ONLY")]
    [InlineData(Roles.Admin, "AI_MEMBER_ONLY")]
    public void BR_AI_11_signed_in_non_member_is_not_treated_as_guest(string role, string code) =>
        Assert.Equal(code, Assert.Throws<ForbiddenException>(() => Access(Guid.NewGuid(), role).ResolveCaller()).Code);

    [Fact]
    public void Guest_without_ip_is_rejected() =>
        Assert.Equal("AI_CLIENT_UNKNOWN", Assert.Throws<AppException>(() => Access(null, null, ip: null).ResolveCaller()).Code);

    [Fact]
    public async Task BR_AI_19_guest_uses_typed_interests_trimmed_and_distinct()
    {
        var access = Access(null, null);
        var (mine, partner) = await access.InterestsAsync(
            access.ResolveCaller(), false, [" Cà phê ", "cà phê", "Xem phim", "  "], CancellationToken.None);
        Assert.Equal(["Cà phê", "Xem phim"], mine);
        Assert.Empty(partner);
    }

    [Fact]
    public async Task Guest_cannot_ask_for_couple_suggestions()
    {
        var access = Access(null, null);
        var ex = await Assert.ThrowsAsync<ForbiddenException>(() =>
            access.InterestsAsync(access.ResolveCaller(), true, null, CancellationToken.None));
        Assert.Equal("AI_LOGIN_REQUIRED", ex.Code);
    }

    [Fact]
    public void Lock_key_is_per_ip_for_guests_and_differs_from_member_key()
    {
        var a = new AiCaller(null, new string('a', 64));
        var b = new AiCaller(null, new string('b', 64));
        Assert.Equal(AiService.LockKey(a), AiService.LockKey(a with { }));
        Assert.NotEqual(AiService.LockKey(a), AiService.LockKey(b));
        Assert.NotEqual(AiService.LockKey(a), AiService.LockKey(new AiCaller(Guid.NewGuid(), null)));
    }
}

public class AiGuestValidationTests
{
    [Fact]
    public void Interests_at_most_20_each_1_to_50_chars()
    {
        var validator = new PlaceSuggestionRequestValidator();
        PlaceSuggestionRequest With(IReadOnlyList<string>? interests) =>
            new(null, null, null, null, false, null, 5, interests);

        Assert.True(validator.Validate(With(null)).IsValid);
        Assert.True(validator.Validate(With(["Cà phê", "Xem phim"])).IsValid);
        Assert.False(validator.Validate(With(Enumerable.Range(0, 21).Select(i => $"S{i}").ToList())).IsValid);
        Assert.False(validator.Validate(With([" "])).IsValid);
        Assert.False(validator.Validate(With([new string('x', 51)])).IsValid);
        Assert.False(new PlanGenerationRequestValidator().Validate(new PlanGenerationRequest(
            new DateOnly(2030, 1, 1), null, null, null, 2, null, false, null, [" "])).IsValid);
    }
}

/// <summary>BR-AI-18, BR-AI-19: hai tham số mới chỉnh được qua BR-ADM-12, đúng kiểu.</summary>
public class FreeModeSettingTests
{
    private static JsonElement Json(string raw) => JsonDocument.Parse(raw).RootElement;

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", true)]
    [InlineData("\"false\"", false)]
    [InlineData("0", false)]
    public void Sales_enabled_is_boolean(string value, bool valid) =>
        Assert.Equal(valid, SettingRules.Check(SettingKeys.SalesEnabled, Json(value)) is null);

    [Theory]
    [InlineData("3", true)]
    [InlineData("0", true)]
    [InlineData("100", true)]
    [InlineData("101", false)]
    [InlineData("-1", false)]
    [InlineData("2.5", false)]
    public void Guest_daily_quota_is_0_to_100(string value, bool valid) =>
        Assert.Equal(valid, SettingRules.Check(SettingKeys.GuestDailyQuota, Json(value)) is null);

    [Theory]
    [InlineData("10", true)]
    [InlineData("0", true)]
    [InlineData("1000", true)]
    [InlineData("1001", false)]
    [InlineData("-1", false)]
    [InlineData("\"10\"", false)]
    public void BR_AI_22_guest_chat_daily_limit_is_0_to_1000_and_editable_by_admin(string value, bool valid)
    {
        Assert.True(SettingRules.IsEditable(SettingKeys.GuestChatDailyLimit));
        Assert.Equal(valid, SettingRules.Check(SettingKeys.GuestChatDailyLimit, Json(value)) is null);
    }
}
