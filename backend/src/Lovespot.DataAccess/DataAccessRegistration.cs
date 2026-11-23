using Amazon;
using Amazon.CognitoIdentityProvider;
using Lovespot.DataAccess.External;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Lovespot.DataAccess;

public static class DataAccessRegistration
{
    /// <summary>
    /// Đăng ký lớp Data Access. Được gọi từ lớp Business (AddBusiness), không gọi thẳng từ API.
    /// Yêu cầu: lớp trên đã đăng ký IAuditActorProvider.
    /// </summary>
    public static IServiceCollection AddDataAccess(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Thiếu ConnectionStrings:Default (đặt qua biến môi trường ConnectionStrings__Default).");
        }

        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString);
            options.AddInterceptors(new AuditActorInterceptor(sp.GetRequiredService<IAuditActorProvider>()));
        });
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());

        // Repository: mỗi module thêm của mình ở đây.
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IAccountCatalogRepository, AccountCatalogRepository>();
        services.AddScoped<ISystemSettingRepository, SystemSettingRepository>();
        services.AddScoped<IBillingRepository, BillingRepository>();
        services.AddScoped<IBookingRepository, BookingRepository>();
        services.AddScoped<ISanctionRepository, SanctionRepository>();
        services.AddScoped<IPlaceRepository, PlaceRepository>();
        services.AddScoped<IShopRepository, ShopRepository>();
        services.AddScoped<IRelationshipRepository, RelationshipRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IMessagingRepository, MessagingRepository>();
        services.AddScoped<ISocialRepository, SocialRepository>();
        services.AddScoped<IAiPlansRepository, AiPlansRepository>();
        services.AddScoped<IModerationRepository, ModerationRepository>();

        services.AddScoped<IExclusiveLock, PostgresExclusiveLock>();

        // Dịch vụ ngoài: bản giả, thay khi chọn nhà cung cấp.
        services.AddScoped<IEmailSender, LoggingEmailSender>();
        services.AddScoped<ISmsSender, LoggingSmsSender>();
        // AI (docs/ai-prompt-contract.md): Ai:Client = Fake (giả lập, chỉ Development hoặc Staging bật Demo; lớp API kiểm tra môi
        // trường), Http (AI_service FastAPI, Ai:BaseUrl, Ai:ApiKey); chưa cấu hình thì dùng bản báo lỗi.
        switch (configuration["Ai:Client"]?.ToLowerInvariant())
        {
            case "fake":
                services.AddSingleton<IAiClient, FakeAiClient>();
                break;
            case "http":
                _ = HttpAiClient.BaseUrl(configuration);
                services.AddHttpClient<IAiClient, HttpAiClient>(HttpAiClient.HttpClientName,
                    client => HttpAiClient.Configure(client, configuration));
                break;
            default:
                services.AddSingleton<IAiClient, NotConfiguredAiClient>();
                break;
        }
        // Cổng thanh toán: Payments:Gateway = Fake (cổng giả lập, chỉ Development; lớp API kiểm tra môi trường).
        // Chưa chọn nhà cung cấp thật thì dùng bản báo lỗi.
        if (string.Equals(configuration["Payments:Gateway"], "Fake", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<FakePaymentGateway>();
            services.AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<FakePaymentGateway>());
            services.AddSingleton<IPaymentGatewaySimulator>(sp => sp.GetRequiredService<FakePaymentGateway>());
        }
        else
        {
            services.AddScoped<IPaymentGateway, NotConfiguredPaymentGateway>();
        }

        // Quản trị tài khoản đăng nhập (BR-ADM-13): Identity:Admin = Cognito (Identity:Cognito:Region, UserPoolId; credential từ
        // role của máy), Fake (chỉ Development hoặc Staging bật Demo; lớp API kiểm tra môi trường). Chưa cấu hình thì bản báo lỗi.
        if (string.Equals(configuration["Identity:Admin"], "Fake", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IIdentityAdmin, FakeIdentityAdmin>();
        }
        else if (string.Equals(configuration["Identity:Admin"], "Cognito", StringComparison.OrdinalIgnoreCase))
        {
            var cognito = configuration.GetSection(CognitoIdentityOptions.Section).Get<CognitoIdentityOptions>() ?? new CognitoIdentityOptions();
            if (string.IsNullOrWhiteSpace(cognito.Region) || string.IsNullOrWhiteSpace(cognito.UserPoolId))
            {
                throw new InvalidOperationException("Identity:Admin = Cognito cần Identity:Cognito:Region và Identity:Cognito:UserPoolId.");
            }

            services.AddSingleton(cognito);
            services.AddSingleton<IAmazonCognitoIdentityProvider>(_ =>
                new AmazonCognitoIdentityProviderClient(RegionEndpoint.GetBySystemName(cognito.Region)));
            services.AddSingleton<IIdentityAdmin, CognitoIdentityAdmin>();
        }
        else
        {
            services.AddSingleton<IIdentityAdmin, NotConfiguredIdentityAdmin>();
        }

        services.AddScoped<IAdminRepository, AdminRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();

        return services;
    }
}
