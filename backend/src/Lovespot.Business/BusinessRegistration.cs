using FluentValidation;
using Lovespot.Business.Accounts;
using Lovespot.Business.Common;
using Lovespot.Business.Jobs;
using Lovespot.Business.Places;
using Lovespot.DataAccess;
using Lovespot.DataAccess.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Lovespot.Business;

public static class BusinessRegistration
{
    /// <summary>
    /// Đăng ký lớp Business, và qua đó lớp Data Access. Lớp API chỉ gọi hàm này,
    /// nên API không cần biết DbContext hay repository.
    /// Yêu cầu: lớp API đã đăng ký ICurrentUser.
    /// </summary>
    public static IServiceCollection AddBusiness(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDataAccess(configuration);
        // Một đối tượng mỗi request cho cả hai interface, để ActAsUser có tác dụng với nhật ký của chính request đó.
        services.AddScoped<CurrentUserAuditActorProvider>();
        services.AddScoped<IAuditActorProvider>(sp => sp.GetRequiredService<CurrentUserAuditActorProvider>());
        services.AddScoped<IAuditActorScope>(sp => sp.GetRequiredService<CurrentUserAuditActorProvider>());
        services.AddScoped<IAccountContextResolver, AccountContextResolver>();
        services.AddSingleton(TimeProvider.System);

        services.AddValidatorsFromAssembly(typeof(BusinessRegistration).Assembly);

        // Service theo module: mỗi module thêm của mình ở đây.
        services.AddScoped<ISystemSettings, SystemSettings>();
        services.AddScoped<IAccountRegistrar, AccountRegistrar>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IPlaceService, PlaceService>();
        services.AddScoped<IPlaceProposalService, PlaceProposalService>();
        services.AddScoped<IShopService, ShopService>();

        // Việc định kỳ.
        services.AddSingleton<IScheduledJobRunner, ScheduledJobRunner>();
        services.AddScoped<IScheduledJob, CloseOverduePendingBookingsJob>();
        services.AddScoped<IScheduledJob, LiftExpiredSuspensionsJob>();
        services.AddScoped<IScheduledJob, ExpireSubscriptionsJob>();

        return services;
    }
}
