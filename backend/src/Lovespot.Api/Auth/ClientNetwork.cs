using System.Net;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.HttpOverrides;

namespace Lovespot.Api.Auth;

/// <summary>
/// IP của người gọi (BR-AI-19: đếm lượt AI của Guest theo IP). API đứng sau Caddy nên IP kết nối là của Caddy; IP thật
/// lấy từ X-Forwarded-For, nhưng CHỈ khi kết nối đến từ proxy đã khai báo ở ForwardedHeaders:KnownProxies (IP cố định của
/// Caddy trong mạng compose). Người ngoài tự gửi X-Forwarded-For thì bị bỏ qua. Chỉ lấy giá trị cuối cùng (ForwardLimit 1),
/// là giá trị do chính Caddy thêm vào.
/// </summary>
public static class ClientNetwork
{
    public const string KnownProxiesKey = "ForwardedHeaders:KnownProxies";

    /// <summary>Không khai báo proxy thì giữ mặc định của ASP.NET Core: chỉ tin loopback (chạy local, không qua proxy).</summary>
    public static ForwardedHeadersOptions BuildOptions(IConfiguration configuration)
    {
        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1,
        };

        var proxies = configuration.GetSection(KnownProxiesKey).Get<string[]>() ?? [];
        if (proxies.Length > 0)
        {
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var proxy in proxies)
            {
                options.KnownProxies.Add(IPAddress.TryParse(proxy, out var ip)
                    ? ip
                    : throw new InvalidOperationException($"{KnownProxiesKey} có giá trị không phải địa chỉ IP: {proxy}"));
            }
        }

        return options;
    }
}

/// <summary>IP của request hiện tại, sau ForwardedHeaders.</summary>
public sealed class HttpRequestClient(IHttpContextAccessor accessor) : IRequestClient
{
    public IPAddress? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress;
}
