using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Moderation;

public interface IAppealService
{
    Task<AppealDto> CreateAsync(Guid sanctionId, CreateAppealRequest request, CancellationToken ct);
    Task<IReadOnlyList<AppealDto>> ListMineAsync(CancellationToken ct);
    Task<PageResult<AdminAppealDto>> ListAsync(AdminAppealsQuery query, CancellationToken ct);
    Task<AppealDto> AcceptAsync(Guid id, HandleAppealRequest request, CancellationToken ct);
    Task<AppealDto> RejectAsync(Guid id, HandleAppealRequest request, CancellationToken ct);
}

/// <summary>UC-MOD-06 Gửi kháng nghị, UC-MOD-07 Xử lý kháng nghị.</summary>
public sealed class AppealService(
    ICurrentUser currentUser,
    ModerationAccess access,
    SanctionManager sanctions,
    IModerationRepository moderation,
    IUserRepository users,
    INotifier notifier,
    IExclusiveLock locks,
    TimeProvider clock,
    IValidator<CreateAppealRequest> createValidator,
    IValidator<HandleAppealRequest> handleValidator,
    IValidator<AdminAppealsQuery> listValidator) : IAppealService
{
    /// <summary>BR-MOD-13: mỗi lần xử phạt được kháng nghị tối đa 3 lần.</summary>
    public const int MaxAppeals = 3;

    /// <summary>
    /// BR-MOD-09: người bị khóa gửi kháng nghị từ màn hình giới hạn. BR-MOD-13: tối đa 3 lần mỗi xử phạt, mỗi lúc một kháng nghị
    /// đang chờ. Xử phạt đã gỡ thì không kháng nghị nữa.
    /// </summary>
    public async Task<AppealDto> CreateAsync(Guid sanctionId, CreateAppealRequest request, CancellationToken ct)
    {
        var me = UserFeatureGuard.RequireMemberOrShop(currentUser, "MOD_ROLE_NOT_ALLOWED");
        await createValidator.ValidateAndThrowAsync(request, ct);
        Appeal appeal = null!;
        await locks.RunAsync(ModerationAccess.UserLock(me), async c =>
        {
            var sanction = await moderation.GetSanctionForUpdateAsync(sanctionId, c);
            if (sanction is null || sanction.UserId != me)
            {
                throw new NotFoundException("MOD_SANCTION_NOT_FOUND", "Không tìm thấy xử phạt.");
            }

            if (sanction.LiftedAt is not null)
            {
                throw new ConflictException("MOD_ALREADY_LIFTED", "Xử phạt đã được gỡ.");
            }

            var existing = await moderation.ListAppealsOfSanctionsAsync([sanction.Id], c);
            if (existing.Any(a => a.Status == AppealStatus.Pending))
            {
                throw new ConflictException("MOD_APPEAL_PENDING", "Đang có kháng nghị chờ xử lý cho xử phạt này.");
            }

            if (existing.Count >= MaxAppeals)
            {
                throw new ConflictException("MOD_APPEAL_LIMIT", $"Mỗi xử phạt được kháng nghị tối đa {MaxAppeals} lần.");
            }

            appeal = new Appeal
            {
                SanctionId = sanction.Id,
                UserId = me,
                Content = request.Content!.Trim(),
                Status = AppealStatus.Pending,
                CreatedAt = clock.GetUtcNow().UtcDateTime,
            };
            moderation.AddAppeal(appeal);
        }, ct);
        return SanctionManager.ToDto(appeal);
    }

    public async Task<IReadOnlyList<AppealDto>> ListMineAsync(CancellationToken ct) =>
        (await moderation.ListAppealsOfUserAsync(UserFeatureGuard.RequireMemberOrShop(currentUser, "MOD_ROLE_NOT_ALLOWED"), ct)).Select(SanctionManager.ToDto).ToList();

    /// <summary>UC-MOD-07: hàng đợi kháng nghị kèm xử phạt gốc; Staff thấy cả kháng nghị ban nhưng chỉ Admin xử lý (BR-MOD-10).</summary>
    public async Task<PageResult<AdminAppealDto>> ListAsync(AdminAppealsQuery query, CancellationToken ct)
    {
        await listValidator.ValidateAndThrowAsync(query, ct);
        AppealStatus? status = query.Status switch
        {
            "all" => null,
            "accepted" => AppealStatus.Accepted,
            "rejected" => AppealStatus.Rejected,
            _ => AppealStatus.Pending,
        };
        var page = new PageQuery(query.Page, query.PageSize);
        var rows = await moderation.ListAppealsAsync(status, page.Skip, page.Take, ct);
        var shown = rows.Take(page.PageSize).ToList();
        var sanctionDtos = (await sanctions.ToDtosAsync(
            await moderation.ListSanctionsByIdsAsync(shown.Select(a => a.SanctionId).Distinct().ToList(), ct), ct)).ToDictionary(s => s.Id);
        var people = shown.Count == 0
            ? new Dictionary<Guid, User>()
            : (await users.GetManyAsync(shown.Select(a => a.UserId).Distinct().ToList(), ct)).ToDictionary(u => u.Id);
        return page.ToResult(rows, a =>
        {
            var sanction = sanctionDtos.GetValueOrDefault(a.SanctionId);
            var person = people.GetValueOrDefault(a.UserId);
            return new AdminAppealDto(
                a.Id, a.SanctionId, a.UserId, a.Content, Naming.ToSnakeCase(a.Status.ToString()), a.Response, a.CreatedAt, a.HandledAt,
                person is null ? null : ProfileCardBuilder.ToLite(person),
                person is null ? null : Naming.ToSnakeCase(person.Status.ToString()),
                sanction,
                sanction is not null && (sanction.Type != "ban" || access.IsAdmin));
        });
    }

    /// <summary>
    /// BR-MOD-10: chấp nhận thì gỡ xử phạt theo BR-MOD-07, loại gỡ Xử sai (không tính vào số lần vi phạm, BR-MOD-06). Kháng nghị
    /// ban vĩnh viễn chỉ Admin xử lý.
    /// </summary>
    public async Task<AppealDto> AcceptAsync(Guid id, HandleAppealRequest request, CancellationToken ct)
    {
        await handleValidator.ValidateAndThrowAsync(request, ct);
        return await HandleAsync(id, async (appeal, sanction, c) =>
        {
            appeal.Status = AppealStatus.Accepted;
            appeal.Response = string.IsNullOrWhiteSpace(request.Response) ? null : request.Response.Trim();
            await sanctions.LiftAsync(
                sanction, SanctionLiftType.WrongDecision, $"Kháng nghị được chấp nhận. {appeal.Response}".Trim(), c);
        }, ct);
    }

    /// <summary>BR-MOD-16: từ chối thì bắt buộc lý do; người kháng nghị thấy lý do.</summary>
    public async Task<AppealDto> RejectAsync(Guid id, HandleAppealRequest request, CancellationToken ct)
    {
        await handleValidator.ValidateAndThrowAsync(request, ct);
        if (string.IsNullOrWhiteSpace(request.Response))
        {
            throw new AppException("MOD_RESPONSE_REQUIRED", "Cần lý do khi từ chối kháng nghị (BR-MOD-16).");
        }

        return await HandleAsync(id, (appeal, _, _) =>
        {
            appeal.Status = AppealStatus.Rejected;
            appeal.Response = request.Response.Trim();
            return Task.CompletedTask;
        }, ct);
    }

    private async Task<AppealDto> HandleAsync(
        Guid id, Func<Appeal, UserSanction, CancellationToken, Task> decide, CancellationToken ct)
    {
        var snapshot = await moderation.GetAppealAsync(id, ct)
            ?? throw new NotFoundException("MOD_APPEAL_NOT_FOUND", "Không tìm thấy kháng nghị.");
        Appeal appeal = null!;
        await locks.RunAsync(ModerationAccess.UserLock(snapshot.UserId), async c =>
        {
            appeal = await moderation.GetAppealForUpdateAsync(id, c) ?? throw new NotFoundException("MOD_APPEAL_NOT_FOUND", "Không tìm thấy kháng nghị.");
            if (appeal.Status != AppealStatus.Pending)
            {
                throw new ConflictException("MOD_APPEAL_NOT_PENDING", "Kháng nghị đã được xử lý.");
            }

            var sanction = await moderation.GetSanctionForUpdateAsync(appeal.SanctionId, c)
                ?? throw new NotFoundException("MOD_SANCTION_NOT_FOUND", "Không tìm thấy xử phạt.");
            if (sanction.Type == SanctionType.Ban)
            {
                access.RequireAdmin("Kháng nghị ban vĩnh viễn do Admin xử lý (BR-MOD-10).");
            }

            await decide(appeal, sanction, c);
            appeal.HandledBy = access.UserId;
            appeal.HandledAt = clock.GetUtcNow().UtcDateTime;
            await notifier.NotifyAsync(appeal.UserId, null, NotificationType.AppealResult, NotificationTargetType.Appeal, appeal.Id, c);
        }, ct);
        return SanctionManager.ToDto(appeal);
    }
}

/// <summary>Việc định kỳ của Moderation; chạy bên trong transaction của việc định kỳ.</summary>
public sealed class ModerationMaintenance(
    IModerationRepository moderation,
    ISystemSettings settings,
    TimeProvider clock)
{
    public const string NoShowFlag = "[no_show]";
    public const string ShopCancelFlag = "[shop_cancel]";
    private const int BatchSize = 200;

    /// <summary>
    /// BR-MOD-08, UC-MOD-08: khóa có thời hạn hết hạn thì tài khoản tự trở lại active, hoặc deactivated nếu đã tự khóa trước đó (BR-MOD-20) (nếu không còn khóa hoặc ban nào
    /// đang hiệu lực). Không ghi lifted_at vì đây là hết hạn, không phải gỡ sớm (BR-MOD-07).
    /// </summary>
    public async Task<int> ReactivateExpiredAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var users = await moderation.GetUsersWithoutLockAsync(UserStatus.Suspended, SanctionManager.Locking, now, BatchSize, ct);
        foreach (var user in users)
        {
            user.Status = SanctionManager.StatusAfterLocksEnd(user);  // BR-MOD-20
        }

        return users.Count;
    }

    /// <summary>
    /// BR-MOD-04, BR-MOD-14, BR-MOD-17: khách không đến từ 3 lần trong 90 ngày, Shop hủy đơn đã xác nhận từ 3 lần trong 30 ngày
    /// thì tạo báo cáo nguồn system vào hàng đợi (mỗi người một cờ open mỗi loại). Không tự xử phạt.
    /// </summary>
    public async Task<int> RaiseFlagsAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var created = 0;

        var noShowThreshold = await settings.GetRequiredAsync<int>(SettingKeys.NoShowFlagThreshold, ct);
        var noShowDays = await settings.GetRequiredAsync<int>(SettingKeys.NoShowWindowDays, ct);
        foreach (var hit in await moderation.FindFrequentNoShowsAsync(now.AddDays(-noShowDays), noShowThreshold, ct))
        {
            created += await FlagAsync(hit.UserId, NoShowFlag, $"Không đến {hit.Count} lần trong {noShowDays} ngày (BR-BKG-11).", now, ct);
        }

        var cancelThreshold = await settings.GetRequiredAsync<int>(SettingKeys.ShopCancelFlagThreshold, ct);
        var cancelDays = await settings.GetRequiredAsync<int>(SettingKeys.ShopCancelWindowDays, ct);
        foreach (var hit in await moderation.FindFrequentShopCancellationsAsync(now.AddDays(-cancelDays), cancelThreshold, ct))
        {
            created += await FlagAsync(hit.UserId, ShopCancelFlag, $"Shop hủy {hit.Count} đơn đã xác nhận trong {cancelDays} ngày (BR-BKG-16).", now, ct);
        }

        return created;
    }

    private async Task<int> FlagAsync(Guid userId, string kind, string text, DateTime now, CancellationToken ct)
    {
        if (await moderation.AnyOpenSystemFlagAsync(ReportTargetType.User, userId, kind, ct))
        {
            return 0;
        }

        moderation.AddReport(new Report
        {
            Source = ReportSource.System,
            TargetType = ReportTargetType.User,
            TargetId = userId,
            Reason = $"{kind} {text}",
            Status = ReportStatus.Open,
            CreatedAt = now,
        });
        return 1;
    }
}

public interface IDevModerationTools
{
    Task<int> RaiseFlagsNowAsync(CancellationToken ct);
    Task<int> ReactivateExpiredNowAsync(CancellationToken ct);
}

/// <summary>Công cụ thử ở Development: chạy ngay việc gắn cờ (mỗi ngày) và việc tự mở khóa (mỗi phút).</summary>
public sealed class DevModerationTools(ModerationMaintenance maintenance, IExclusiveLock locks) : IDevModerationTools
{
    public async Task<int> RaiseFlagsNowAsync(CancellationToken ct)
    {
        var count = 0;
        await locks.RunAsync(7005, async c => count = await maintenance.RaiseFlagsAsync(c), ct);
        return count;
    }

    public async Task<int> ReactivateExpiredNowAsync(CancellationToken ct)
    {
        var count = 0;
        await locks.RunAsync(7002, async c => count = await maintenance.ReactivateExpiredAsync(c), ct);
        return count;
    }
}
