using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace Lovespot.Api.Auth;

/// <summary>
/// Xác thực và phân quyền. Mode Dev: API tự ký token (Development, hoặc Staging bật Demo). Mode Cognito: chỉ nhận ID token của
/// Cognito (xem <see cref="CognitoTokens"/>). Hai mode cho ra cùng các claim sub, email, email_verified.
/// </summary>
public static class AuthSetup
{
    public static void AddLovespotAuth(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var auth = builder.Configuration.GetSection(AuthOptions.Section).Get<AuthOptions>() ?? new AuthOptions();
        Validate(auth, builder.Environment, builder.Configuration);

        services.AddOptions<AuthOptions>().Bind(builder.Configuration.GetSection(AuthOptions.Section));
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<IRequestClient, HttpRequestClient>();
        services.AddScoped<IExternalIdentityProvider, TokenClaimsIdentityProvider>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AccountAuthorizationResultHandler>();

        if (auth.Mode == AuthMode.Dev)
        {
            services.AddSingleton<IDevTokenIssuer, DevTokenIssuer>();
        }

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                if (auth.Mode == AuthMode.Dev)
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        NameClaimType = JwtClaims.Subject,
                        RoleClaimType = JwtClaims.Role,
                        ClockSkew = TimeSpan.FromSeconds(30),
                        ValidIssuer = auth.Dev.Issuer,
                        ValidAudience = auth.Dev.Audience,
                        IssuerSigningKey = auth.Dev.CreateKey(),
                    };
                }
                else
                {
                    // Issuer của Cognito chính là Authority. Khóa ký: JwtBearer đọc {Authority}/.well-known/openid-configuration
                    // rồi jwks.json, lưu cache (làm mới định kỳ 12 giờ, và ngay khi gặp kid lạ nhưng không quá 5 phút một lần).
                    options.Authority = auth.Authority;
                    options.AutomaticRefreshInterval = TimeSpan.FromHours(12);
                    options.RefreshInterval = TimeSpan.FromMinutes(5);
                    options.TokenValidationParameters = CognitoTokens.ValidationParameters(auth);
                }

                options.Events = new JwtBearerEvents
                {
                    // SignalR gửi token qua query "access_token" khi dùng WebSocket.
                    OnMessageReceived = context =>
                    {
                        var token = context.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },
                    OnTokenValidated = context =>
                    {
                        // Chữ ký, issuer, aud, hạn đã kiểm ở TokenValidationParameters; còn lại loại token.
                        if (auth.Mode == AuthMode.Cognito && CognitoTokens.TokenUseError(context.Principal!) is { } error)
                        {
                            context.Fail(error);
                        }

                        return Task.CompletedTask;
                    },
                };
            });

        // BR-ADM-15: chưa đồng ý phiên bản chính sách mới thì chỉ gọi được sign-in, GET /api/me và API đồng ý.
        static bool ConsentOk(AuthorizationHandlerContext c) => !c.User.HasClaim(JwtClaims.ConsentRequired, "true");

        static void RequireAccount(AuthorizationPolicyBuilder p, params string[] statuses) =>
            p.RequireAuthenticatedUser().RequireClaim(JwtClaims.Status, statuses).RequireAssertion(ConsentOk);

        services.AddAuthorizationBuilder()
            // [Authorize] không ghi policy: phải có tài khoản đang active.
            .SetDefaultPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireClaim(JwtClaims.Status, AccountStatuses.Active)
                .RequireAssertion(ConsentOk)
                .Build())
            .AddPolicy(Policies.SignedIn, p => p.RequireAuthenticatedUser())
            .AddPolicy(Policies.GuestOrActiveAccount, p => p.RequireAssertion(c =>
                c.User.Identity?.IsAuthenticated == true
                    ? c.User.HasClaim(JwtClaims.Status, AccountStatuses.Active) && ConsentOk(c)
                    : c.Resource is not HttpContext http || http.Request.Headers.Authorization.Count == 0))
            .AddPolicy(Policies.AccountReadable, p => RequireAccount(
                p, AccountStatuses.Active, AccountStatuses.Suspended, AccountStatuses.Banned))
            // BR-ACC-17: đã rút đồng ý thì tài khoản ở trạng thái deactivated mà vẫn phải gọi được các API này.
            .AddPolicy(Policies.AccountReadableConsentPending, p => p.RequireAuthenticatedUser().RequireAssertion(c =>
                c.User.FindFirst(JwtClaims.Status)?.Value is AccountStatuses.Active or AccountStatuses.Suspended or AccountStatuses.Banned
                || (c.User.HasClaim(JwtClaims.Status, AccountStatuses.Deactivated) && c.User.HasClaim(JwtClaims.ConsentRequired, "true"))))
            .AddPolicy(Policies.StaffOrAdmin, p =>
            {
                RequireAccount(p, AccountStatuses.Active);
                p.RequireClaim(JwtClaims.Role, Roles.Staff, Roles.Admin);
            })
            .AddPolicy(Policies.AdminOnly, p =>
            {
                RequireAccount(p, AccountStatuses.Active);
                p.RequireClaim(JwtClaims.Role, Roles.Admin);
            })
            .AddPolicy(Policies.ShopOnly, p =>
            {
                RequireAccount(p, AccountStatuses.Active);
                p.RequireClaim(JwtClaims.Role, Roles.Shop);
            });
    }

    /// <summary>Đặt sau UseAuthentication, trước UseAuthorization.</summary>
    public static void UseAccountContext(this WebApplication app) => app.UseMiddleware<AccountContextMiddleware>();

    private static void Validate(AuthOptions auth, IHostEnvironment env, IConfiguration configuration)
    {
        switch (auth.Mode)
        {
            case AuthMode.Dev when !DemoMode.FakesAllowed(env, configuration):
                throw new InvalidOperationException("Auth:Mode = Dev chỉ dùng ở Development hoặc Staging bật chế độ Demo.");
            case AuthMode.Dev when auth.Dev.SigningKey.Length < 32:
                throw new InvalidOperationException("Auth:Dev:SigningKey phải dài ít nhất 32 ký tự.");
            case AuthMode.Cognito when CognitoTokens.ParsePool(auth.Authority) is null || string.IsNullOrWhiteSpace(auth.Audience):
                throw new InvalidOperationException(
                    "Auth:Mode = Cognito cần Auth:Authority = https://cognito-idp.{region}.amazonaws.com/{userPoolId} "
                    + "và Auth:Audience (app client id).");
        }
    }
}
