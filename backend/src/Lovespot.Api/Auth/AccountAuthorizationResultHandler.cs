using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Auth;

/// <summary>
/// Bị từ chối quyền (403) thì trả ProblemDetails có "code", để web biết chuyển sang màn hình nào:
/// hoàn tất hồ sơ, đăng nhập lại để mở tài khoản tự khóa (BR-ACC-08), hay màn hình giới hạn (BR-MOD-09).
/// </summary>
public sealed class AccountAuthorizationResultHandler(IProblemDetailsService problemDetails) : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (!authorizeResult.Forbidden || context.User.Identity?.IsAuthenticated != true)
        {
            await _default.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        var (code, title) = context.User.FindFirst(JwtClaims.Status)?.Value switch
        {
            null => ("ACC_PROFILE_REQUIRED", "Cần hoàn tất hồ sơ trước."),
            AccountStatuses.Deactivated => ("ACC_DEACTIVATED", "Tài khoản đang tự khóa; đăng nhập lại để mở."),
            AccountStatuses.Suspended or AccountStatuses.Banned => ("ACC_RESTRICTED", "Tài khoản đang bị khóa."),
            _ => ("AUTH_FORBIDDEN", "Không có quyền thực hiện thao tác này."),
        };

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await problemDetails.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = title,
                Extensions = { ["code"] = code },
            },
        });
    }
}
