using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Lovespot.Api.Auth;

public enum AuthMode
{
    /// <summary>Token do chính API ký bằng khóa đối xứng, cấp qua /api/dev/token. Chỉ dùng ở Development.</summary>
    Dev,

    /// <summary>Token do Amazon Cognito cấp; khóa công khai lấy tự động từ Authority (JWKS).</summary>
    Cognito,
}

/// <summary>
/// Section "Auth" trong appsettings. Đổi từ Dev sang Cognito chỉ cần đổi cấu hình:
/// Auth__Mode=Cognito, Auth__Authority=https://cognito-idp.{region}.amazonaws.com/{userPoolId},
/// Auth__Audience={appClientId}.
/// </summary>
public sealed class AuthOptions
{
    public const string Section = "Auth";

    public AuthMode Mode { get; init; } = AuthMode.Cognito;

    /// <summary>Issuer của Cognito user pool. Bắt buộc khi Mode = Cognito.</summary>
    public string Authority { get; init; } = string.Empty;

    /// <summary>App client id của Cognito. Bắt buộc khi Mode = Cognito.</summary>
    public string Audience { get; init; } = string.Empty;

    public DevTokenOptions Dev { get; init; } = new();
}

public sealed class DevTokenOptions
{
    public string Issuer { get; init; } = "lovespot-dev";
    public string Audience { get; init; } = "lovespot-dev";

    /// <summary>Ít nhất 32 ký tự. Chỉ có ở appsettings.Development.json, dùng cho máy local.</summary>
    public string SigningKey { get; init; } = string.Empty;

    public int TokenMinutes { get; init; } = 60;

    public SymmetricSecurityKey CreateKey() => new(Encoding.UTF8.GetBytes(SigningKey));
}
