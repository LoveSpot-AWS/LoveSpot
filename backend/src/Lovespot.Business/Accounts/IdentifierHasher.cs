using System.Security.Cryptography;
using System.Text;
using Lovespot.Business.Common;
using Microsoft.Extensions.Configuration;

namespace Lovespot.Business.Accounts;

/// <summary>
/// BR-ACC-19: băm email, số điện thoại bằng HMAC-SHA256 với khóa bí mật Security:IdentifierHashKey (môi trường thật đặt qua
/// biến môi trường hoặc Secrets Manager). Có khóa thì không dò ngược bằng cách băm thử danh sách email; không lưu dữ liệu gốc.
/// </summary>
public interface IIdentifierHasher
{
    /// <summary>Email viết thường, bỏ khoảng trắng hai đầu.</summary>
    string HashEmail(string email);

    /// <summary>Số điện thoại dạng quốc tế đã lưu, bỏ khoảng trắng hai đầu.</summary>
    string HashPhone(string phone);
}

public sealed class HmacIdentifierHasher(IConfiguration configuration) : IIdentifierHasher
{
    public const string ConfigKey = "Security:IdentifierHashKey";
    public const int MinKeyLength = 32;

    public string HashEmail(string email) => Hash(Key(), email.Trim().ToLowerInvariant());

    public string HashPhone(string phone) => Hash(Key(), phone.Trim());

    public static string Hash(string key, string value) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(value)));

    private string Key()
    {
        var key = configuration[ConfigKey];
        return key is { Length: >= MinKeyLength }
            ? key
            : throw new AppException(
                "SYS_CONFIG_MISSING", $"Chưa cấu hình {ConfigKey} (tối thiểu {MinKeyLength} ký tự).", statusCode: 500);
    }
}
