using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace Lovespot.Api.Auth;

/// <summary>
/// Tài liệu OpenAPI (/openapi/v1.json) và trang thử API Scalar (/scalar), chỉ bật ở Development.
/// Tài liệu khai báo kiểu xác thực Bearer, nên trang thử có ô nhập token lấy từ POST /api/dev/token.
/// </summary>
public static class OpenApiSetup
{
    private const string Scheme = "Bearer";

    public static void AddLovespotOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[Scheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Development: lấy token bằng POST /api/dev/token {\"sub\":\"dev-admin\",\"email\":\"admin@lovespot.local\"}.",
            };
            document.Security ??= [];
            document.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(Scheme, document)] = [] });
            return Task.CompletedTask;
        }));

    public static void MapLovespotApiReference(this WebApplication app)
    {
        app.MapOpenApi();
        app.MapScalarApiReference(options => options
            .WithTitle("Lovespot API")
            .AddPreferredSecuritySchemes(Scheme));
    }
}
