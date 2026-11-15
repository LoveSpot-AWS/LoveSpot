using Lovespot.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Lovespot.Api.Controllers;

/// <param name="Mode">
/// "cognito": đăng nhập bằng Amazon Cognito (Amplify, SRP) với region, user pool, app client bên dưới.
/// "demo": Staging bật Demo, đăng nhập bằng email và mã truy cập chung (POST /api/demo/token).
/// "dev": máy local, POST /api/dev/token.
/// </param>
/// <param name="Demo">Staging bật Demo: web hiện dải "DEMO – dữ liệu thử" (vẫn đúng khi đăng nhập bằng Cognito).</param>
public sealed record AuthConfigDto(string Mode, bool Demo, string? Region, string? UserPoolId, string? ClientId);

/// <summary>
/// Web hỏi lúc mở trang để cấu hình đăng nhập (deploy/cognito-setup.md mục E2): không có biến build, một image web dùng cho mọi
/// môi trường. Không có gì bí mật: pool id, client id của SPA vốn gửi xuống trình duyệt.
/// </summary>
[ApiController]
[Route("api/auth")]
[AllowAnonymous]
public sealed class AuthConfigController(IOptions<AuthOptions> options, IWebHostEnvironment env, IConfiguration configuration) : ControllerBase
{
    [HttpGet("config")]
    public AuthConfigDto Config()
    {
        var auth = options.Value;
        var demo = DemoMode.IsActive(env, configuration);
        if (auth.Mode == AuthMode.Cognito)
        {
            var pool = CognitoTokens.ParsePool(auth.Authority)!;
            return new AuthConfigDto("cognito", demo, pool.Region, pool.UserPoolId, auth.Audience);
        }

        return new AuthConfigDto(demo ? "demo" : "dev", demo, null, null, null);
    }
}
