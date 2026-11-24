using FluentValidation;
using Lovespot.Business.Admin;
using Lovespot.Business.Admin.Restore;
using Lovespot.Business.Accounts;
using Lovespot.Business.AiPlans;
using Lovespot.Business.Billing;
using Lovespot.Business.Bookings;
using Lovespot.Business.Common;
using Lovespot.Business.Jobs;
using Lovespot.Business.Moderation;
using Lovespot.Business.Messaging;
using Lovespot.Business.Notifications;
using Lovespot.Business.Places;
using Lovespot.Business.Relationships;
using Lovespot.Business.Social;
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
    /// Yêu cầu: lớp API đã đăng ký ICurrentUser và IRealtimePusher.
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
        services.AddSingleton<IIdentifierHasher, HmacIdentifierHasher>();
        services.AddSingleton<IClientIpHasher, HmacClientIpHasher>();
        services.AddScoped<IAccountRegistrar, AccountRegistrar>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IPlaceService, PlaceService>();
        // BR-PLC-23: nguồn dữ liệu được phép nhập ở môi trường này (Places:AllowedDataProviders; thiếu thì không nguồn nào).
        services.AddSingleton(DataProviderPolicy.FromConfiguration(configuration));
        services.AddScoped<IPlaceProposalService, PlaceProposalService>();
        services.AddScoped<IShopService, ShopService>();

        // Thông báo dùng chung: một Notifier mỗi request cho cả ghi và đẩy realtime.
        services.AddScoped<Notifier>();
        services.AddScoped<INotifier>(sp => sp.GetRequiredService<Notifier>());
        services.AddScoped<INotificationDispatcher>(sp => sp.GetRequiredService<Notifier>());
        services.AddScoped<IRealtimeOutbox>(sp => sp.GetRequiredService<Notifier>());
        services.AddScoped<INotificationService, NotificationService>();

        services.AddScoped<RelationshipGuard>();
        services.AddScoped<ProfileCardBuilder>();
        services.AddScoped<IMatchingService, MatchingService>();
        services.AddScoped<ICoupleService, CoupleService>();
        services.AddScoped<IConnectionService, ConnectionService>();
        services.AddScoped<IFollowService, FollowService>();
        services.AddScoped<IBlockService, BlockService>();
        services.AddScoped<IUserDirectoryService, UserDirectoryService>();
        services.AddScoped<IMessagingService, MessagingService>();

        services.AddScoped<SocialAccess>();
        services.AddScoped<SocialViewBuilder>();
        services.AddScoped<MentionWriter>();
        services.AddScoped<IPostService, PostService>();
        services.AddScoped<IInteractionService, InteractionService>();
        services.AddScoped<IReactionTypeAdminService, ReactionTypeAdminService>();

        services.AddScoped<SubscriptionLifecycle>();
        services.AddScoped<PaymentProcessor>();
        services.AddScoped<BillingMaintenance>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<IAdminBillingService, AdminBillingService>();
        services.AddScoped<IDevBillingTools, DevBillingTools>();

        services.AddScoped<AiAccess>();
        services.AddScoped<IAiService, AiService>();
        services.AddScoped<IPlanService, PlanService>();

        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<BookingMaintenance>();

        services.AddScoped<ModerationAccess>();
        services.AddScoped<SanctionManager>();
        services.AddScoped<ViolationCounter>();
        services.AddScoped<ISanctionService, SanctionService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IAppealService, AppealService>();
        services.AddScoped<ModerationMaintenance>();
        services.AddScoped<IDevModerationTools, DevModerationTools>();

        services.AddScoped<IPlaceEditService, PlaceEditService>();
        // UC-PLC-10, BR-PLC-24: ảnh quán trong kho ảnh (S3 + CloudFront), URL hiển thị ghép Media:BaseUrl.
        services.AddScoped<IPlaceImageService, PlaceImageService>();
        services.AddSingleton<MediaUrls>();
        services.AddSingleton<IDevMediaStore, DevMediaStore>();
        services.AddScoped<IPlaceImportService, PlaceImportService>();
        services.AddScoped<SettingValidator>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IAdminUserService, AdminUserService>();
        services.AddScoped<IStatsService, StatsService>();
        services.AddScoped<RestoreRules>();
        services.AddScoped<RestorePlanner>();
        services.AddScoped<IAuditLogService, AuditLogService>();

        // Việc định kỳ.
        services.AddSingleton<IScheduledJobRunner, ScheduledJobRunner>();
        services.AddScoped<IScheduledJob, CloseOverduePendingBookingsJob>();
        services.AddScoped<IScheduledJob, LiftExpiredSuspensionsJob>();
        services.AddScoped<IScheduledJob, RaiseModerationFlagsJob>();
        services.AddScoped<IScheduledJob, ExpireSubscriptionsJob>();
        services.AddScoped<IScheduledJob, FailStalePaymentsJob>();

        return services;
    }
}
