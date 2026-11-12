using System.Net;
using Lovespot.Business.Accounts;
using Lovespot.Business.Common;
using Microsoft.Extensions.Configuration;

namespace Lovespot.Business.AiPlans;

/// <summary>
/// BR-AI-19: đếm lượt AI của Guest theo IP mà không lưu IP gốc: HMAC-SHA256 với khóa bí mật riêng
/// Security:ClientIpHashKey (khác khóa băm email, để lộ một khóa không ảnh hưởng dữ liệu kia).
/// </summary>
public interface IClientIpHasher
{
    /// <summary>Hex chữ thường, 64 ký tự. IPv4 dạng IPv6 (::ffff:a.b.c.d) được đổi về IPv4 trước khi băm.</summary>
    string Hash(IPAddress ip);
}

public sealed class HmacClientIpHasher(IConfiguration configuration) : IClientIpHasher
{
    public const string ConfigKey = "Security:ClientIpHashKey";
    public const int MinKeyLength = 32;

    public string Hash(IPAddress ip)
    {
        var key = configuration[ConfigKey];
        if (key is not { Length: >= MinKeyLength })
        {
            throw new AppException(
                "SYS_CONFIG_MISSING", $"Chưa cấu hình {ConfigKey} (tối thiểu {MinKeyLength} ký tự).", statusCode: 500);
        }

        var normalized = ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
        return HmacIdentifierHasher.Hash(key, normalized.ToString());
    }
}
