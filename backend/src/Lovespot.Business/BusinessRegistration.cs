using FluentValidation;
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
        services.AddScoped<IAuditActorProvider, CurrentUserAuditActorProvider>();

        services.AddValidatorsFromAssembly(typeof(BusinessRegistration).Assembly);

        // Service theo module: mỗi module thêm của mình ở đây.
        services.AddScoped<IPlaceService, PlaceService>();

        // Việc định kỳ.
        services.AddSingleton<IScheduledJobRunner, ScheduledJobRunner>();
        services.AddScoped<IScheduledJob, CloseOverduePendingBookingsJob>();
        services.AddScoped<IScheduledJob, LiftExpiredSuspensionsJob>();
        services.AddScoped<IScheduledJob, ExpireSubscriptionsJob>();

        return services;
    }
}
