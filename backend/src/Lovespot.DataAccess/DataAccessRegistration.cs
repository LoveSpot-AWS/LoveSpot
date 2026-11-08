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

        services.AddScoped<IExclusiveLock, PostgresExclusiveLock>();

        // Dịch vụ ngoài: bản giả, thay khi chọn nhà cung cấp.
        services.AddScoped<IEmailSender, LoggingEmailSender>();
        services.AddScoped<ISmsSender, LoggingSmsSender>();
        services.AddScoped<IAiClient, NotConfiguredAiClient>();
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

        return services;
    }
}
