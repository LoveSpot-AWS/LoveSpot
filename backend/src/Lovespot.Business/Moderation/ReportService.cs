using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.Business.Relationships;
using Lovespot.Business.Social;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Moderation;

public interface IReportService
{
    Task<MyReportDto> CreateAsync(CreateReportRequest request, CancellationToken ct);
    Task<PageResult<MyReportDto>> ListMineAsync(PageQuery page, CancellationToken ct);
    Task<PageResult<AdminReportDto>> ListAsync(AdminReportsQuery query, CancellationToken ct);
    Task<ReportDetailDto> GetDetailAsync(Guid id, CancellationToken ct);
    Task<ReportDetailDto> ResolveAsync(Guid id, ResolveReportRequest request, CancellationToken ct);
    Task<ReportDetailDto> RejectAsync(Guid id, RejectReportRequest request, CancellationToken ct);
}

/// <summary>UC-MOD-01 Báo cáo, UC-MOD-02 Xử lý báo cáo.</summary>
public sealed class ReportService(
    ICurrentUser currentUser,
    ModerationAccess access,
    SanctionManager sanctions,
    IModerationRepository moderation,
    IUserRepository users,
    ISocialRepository social,
    IPlaceRepository places,
    IMessagingRepository messaging,
    IBookingRepository bookings,
    IShopRepository shops,
    ISystemSettings settings,
    ViolationCounter violations,
    INotifier notifier,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<CreateReportRequest> createValidator,
    IValidator<ResolveReportRequest> resolveValidator,
    IValidator<RejectReportRequest> rejectValidator,
    IValidator<AdminReportsQuery> listValidator,
    IValidator<PageQuery> pageValidator) : IReportService
{
    public const int MessageContextSize = 5;
    public const int BookingConversationSize = 50;

    // ---------- Người dùng ----------

    /// <summary>
    /// UC-MOD-01, BR-MOD-01. Người báo cáo phải đang thấy được đối tượng (tin nhắn: là người trong cuộc trò chuyện; đơn: là khách
    /// hoặc Shop của đơn); không tự báo cáo mình; mỗi người một báo cáo open cho mỗi đối tượng.
    /// </summary>
    public async Task<MyReportDto> CreateAsync(CreateReportRequest request, CancellationToken ct)
    {
        await createValidator.ValidateAndThrowAsync(request, ct);
        var me = currentUser.UserId!.Value;
        if (currentUser.Role is not (Roles.Member or Roles.Shop))
        {
            throw new ForbiddenException("MOD_ROLE_NOT_ALLOWED", "Chức năng chỉ dành cho Member và Shop.");
        }

        var targetType = ParseTarget(request.TargetType!);
        await EnsureReportableAsync(me, targetType, request.TargetId, ct);
        if (await moderation.AnyOpenReportAsync(me, targetType, request.TargetId, ct))
        {
            throw new ConflictException("MOD_ALREADY_REPORTED", "Bạn đã báo cáo đối tượng này và báo cáo đang chờ xử lý.");
        }

        var report = new Report
        {
            ReporterId = me,
            Source = ReportSource.User,
            TargetType = targetType,
            TargetId = request.TargetId,
            Reason = request.Reason!.Trim(),
            Status = ReportStatus.Open,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        moderation.AddReport(report);
        await unitOfWork.SaveChangesAsync(ct);
        return ToMyDto(report);
    }

    /// <summary>BR-MOD-16: người báo cáo thấy trạng thái và ghi chú kết quả, không thấy hình phạt cụ thể.</summary>
    public async Task<PageResult<MyReportDto>> ListMineAsync(PageQuery page, CancellationToken ct)
    {
        var me = UserFeatureGuard.RequireMemberOrShop(currentUser, "MOD_ROLE_NOT_ALLOWED");
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var rows = await moderation.ListReportsByReporterAsync(me, page.Skip, page.Take, ct);
        return page.ToResult(rows, ToMyDto);
    }

    // ---------- Staff ----------

    /// <summary>BR-MOD-14: báo cáo của người dùng và cờ của hệ thống chung một hàng đợi, cũ nhất trước.</summary>
    public async Task<PageResult<AdminReportDto>> ListAsync(AdminReportsQuery query, CancellationToken ct)
    {
        await listValidator.ValidateAndThrowAsync(query, ct);
        ReportStatus? status = query.Status switch
        {
            "all" => null,
            "resolved" => ReportStatus.Resolved,
            "rejected" => ReportStatus.Rejected,
            _ => ReportStatus.Open,
        };
        ReportSource? source = query.Source switch
        {
            "user" => ReportSource.User,
            "system" => ReportSource.System,
            _ => null,
        };
        var page = new PageQuery(query.Page, query.PageSize);
        var rows = await moderation.ListReportsAsync(
            status, source, query.TargetType is { } t ? ParseTarget(t) : null, page.Skip, page.Take, ct);
        var reporters = await ReportersAsync(rows.Take(page.PageSize).ToList(), ct);
        return page.ToResult(rows, r => ToAdminDto(r, reporters));
    }

    /// <summary>
    /// UC-MOD-02: đối tượng, người vi phạm kèm số lần vi phạm (BR-MOD-06) và số lần không đến, Shop hủy đơn; ngữ cảnh:
    /// tin nhắn bị báo cáo kèm 5 tin trước, 5 tin sau (BR-MSG-07), hoặc cuộc trò chuyện giữa khách và quán (BR-BKG-12).
    /// </summary>
    public async Task<ReportDetailDto> GetDetailAsync(Guid id, CancellationToken ct)
    {
        var report = await moderation.GetReportAsync(id, ct) ?? throw ReportNotFound();
        var reporters = await ReportersAsync([report], ct);
        var target = await DescribeTargetAsync(report, ct);
        var offenderId = await OffenderOfAsync(report, ct);
        var offender = offenderId is { } oid ? await OffenderAsync(oid, ct) : null;
        var context = await ContextAsync(report, ct);
        var issued = await sanctions.ToDtosAsync(await moderation.ListSanctionsOfReportAsync(report.Id, ct), ct);
        return new ReportDetailDto(ToAdminDto(report, reporters), target, offender, context, issued);
    }

    /// <summary>
    /// UC-MOD-02: xử lý báo cáo. BR-MOD-02: ẩn bài, xóa mềm bình luận, ẩn địa điểm sai thông tin (không phạt ai);
    /// tin nhắn không ẩn (BR-MSG-06). Xử phạt người vi phạm; nội dung của Shop thì phạt tài khoản Shop (BR-MOD-11).
    /// BR-MOD-16: ghi chú kết quả bắt buộc. BR-MOD-12: người báo cáo nhận report_result; cờ của hệ thống thì không.
    /// </summary>
    public async Task<ReportDetailDto> ResolveAsync(Guid id, ResolveReportRequest request, CancellationToken ct)
    {
        await resolveValidator.ValidateAndThrowAsync(request, ct);
        var snapshot = await moderation.GetReportAsync(id, ct) ?? throw ReportNotFound();
        var offenderId = await OffenderOfAsync(snapshot, ct);
        if (request.Sanction is not null && offenderId is null)
        {
            throw new AppException("MOD_NO_OFFENDER", "Báo cáo này không có người để xử phạt (BR-MOD-02).");
        }

        await locks.RunAsync(PairLock.Key("report", id, id), async c =>
        {
            if (offenderId is { } lockUser)
            {
                await locks.LockAsync(ModerationAccess.UserLock(lockUser), c);
            }

            var report = await OpenReportAsync(id, c);
            if (request.HideContent)
            {
                await HideAsync(report, c);
            }

            if (request.Sanction is { } sanction)
            {
                await sanctions.IssueAsync(offenderId!.Value, sanction, report.Id, c);
            }

            Close(report, ReportStatus.Resolved, request.Note!);
            await NotifyReporterAsync(report, c);
        }, ct);

        return await GetDetailAsync(id, ct);
    }

    /// <summary>BR-MOD-02: không vi phạm thì bác; BR-MOD-16: bắt buộc ghi chú; BR-MOD-12: người báo cáo nhận report_result.</summary>
    public async Task<ReportDetailDto> RejectAsync(Guid id, RejectReportRequest request, CancellationToken ct)
    {
        await rejectValidator.ValidateAndThrowAsync(request, ct);
        await locks.RunAsync(PairLock.Key("report", id, id), async c =>
        {
            var report = await OpenReportAsync(id, c);
            Close(report, ReportStatus.Rejected, request.Note!);
            await NotifyReporterAsync(report, c);
        }, ct);
        return await GetDetailAsync(id, ct);
    }

    // ---------- Phụ ----------

    private async Task<Report> OpenReportAsync(Guid id, CancellationToken ct)
    {
        var report = await moderation.GetReportForUpdateAsync(id, ct) ?? throw ReportNotFound();
        return report.Status == ReportStatus.Open
            ? report
            : throw new ConflictException("MOD_REPORT_NOT_OPEN", "Báo cáo đã được xử lý.");
    }

    private void Close(Report report, ReportStatus status, string note)
    {
        report.Status = status;
        report.ResolutionNote = note.Trim();
        report.HandledBy = access.UserId;
        report.ResolvedAt = clock.GetUtcNow().UtcDateTime;
    }

    private async Task NotifyReporterAsync(Report report, CancellationToken ct)
    {
        if (report.Source == ReportSource.User && report.ReporterId is { } reporter)
        {
            await notifier.NotifyAsync(reporter, null, NotificationType.ReportResult, NotificationTargetType.Report, report.Id, ct);
        }
    }

    private async Task HideAsync(Report report, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        switch (report.TargetType)
        {
            case ReportTargetType.Post:
                var post = await social.GetPostIncludingDeletedForUpdateAsync(report.TargetId, ct) ?? throw TargetGone();
                post.Status = PostStatus.Hidden; // BR-SOC-07: tác giả không tự khôi phục được.
                break;
            case ReportTargetType.Comment:
                if (await social.GetCommentForUpdateAsync(report.TargetId, ct) is { } comment)
                {
                    comment.DeletedAt = now;
                }

                break;
            case ReportTargetType.Place:
                var place = await places.GetForUpdateAsync(report.TargetId, ct) ?? throw TargetGone();
                place.Status = PlaceStatus.Hidden;
                break;
            default:
                throw new AppException("MOD_CANNOT_HIDE", "Chỉ ẩn được bài, bình luận và địa điểm; tin nhắn giữ làm bằng chứng (BR-MSG-06).");
        }
    }

    /// <summary>
    /// Người vi phạm: người bị báo cáo; tác giả bài, bình luận, tin nhắn (của Shop thì là tài khoản Shop, BR-MOD-11);
    /// với đơn đặt chỗ là bên bị báo cáo. Địa điểm không có người vi phạm (BR-MOD-02).
    /// </summary>
    private async Task<Guid?> OffenderOfAsync(Report report, CancellationToken ct)
    {
        switch (report.TargetType)
        {
            case ReportTargetType.User:
                return report.TargetId;
            case ReportTargetType.Post:
                return (await social.GetPostIncludingDeletedForUpdateAsync(report.TargetId, ct))?.UserId;
            case ReportTargetType.Comment:
                return (await social.GetCommentIncludingDeletedAsync(report.TargetId, ct))?.UserId;
            case ReportTargetType.Message:
                return (await messaging.GetMessageAsync(report.TargetId, ct))?.SenderId;
            case ReportTargetType.Booking:
                var booking = await bookings.GetDetailsAsync(report.TargetId, ct);
                if (booking is null || report.ReporterId is not { } reporter)
                {
                    return null;
                }

                return reporter == booking.Booking.UserId ? booking.Shop.OwnerUserId : booking.Booking.UserId;
            default:
                return null;
        }
    }

    private async Task EnsureReportableAsync(Guid me, ReportTargetType type, Guid targetId, CancellationToken ct)
    {
        var viewer = new SocialViewer(me, SocialAccess.VisibleAuthorStatuses);
        Guid? owner = null;
        var visible = false;
        switch (type)
        {
            case ReportTargetType.User:
                var user = await users.GetAsync(targetId, ct);
                owner = user?.Id;
                // BR-MOD-19: đã chặn nhau (bất kỳ chiều nào) vẫn báo cáo được tài khoản người kia và tin nhắn trong cuộc
                // trò chuyện giữa hai người; bài và bình luận đã ẩn với nhau thì không (bộ lọc chặn của Social bên dưới).
                visible = user is not null && IsReportableUser(user);
                break;
            case ReportTargetType.Post:
                var post = (await social.GetVisiblePostsAsync(viewer, [targetId], ct)).FirstOrDefault();
                owner = post?.UserId;
                visible = post is not null;
                break;
            case ReportTargetType.Comment:
                var comment = await social.GetVisibleCommentAsync(viewer, targetId, ct);
                owner = comment?.UserId;
                visible = comment is not null && (await social.GetVisiblePostsAsync(viewer, [comment.PostId], ct)).Count > 0;
                break;
            case ReportTargetType.Place:
                var place = await places.GetByIdAsync(targetId, ct);
                visible = place is { Status: PlaceStatus.Active };
                break;
            case ReportTargetType.Message:
                var message = await messaging.GetMessageAsync(targetId, ct);
                var conversation = message is null ? null : await messaging.GetConversationAsync(message.ConversationId, ct);
                owner = message?.SenderId;
                visible = conversation is not null && await IsParticipantAsync(conversation, me, ct);
                break;
            case ReportTargetType.Booking:
                var booking = await bookings.GetDetailsAsync(targetId, ct);
                visible = booking is not null && (booking.Booking.UserId == me || booking.Shop.OwnerUserId == me);
                break;
        }

        if (!visible)
        {
            throw new NotFoundException("MOD_TARGET_NOT_FOUND", "Không tìm thấy đối tượng để báo cáo.");
        }

        if (owner == me)
        {
            throw new AppException("MOD_CANNOT_REPORT_SELF", "Không tự báo cáo chính mình.");
        }
    }

    /// <summary>BR-MOD-01, BR-MOD-19: tài khoản Member hoặc Shop chưa tự khóa; không xét quan hệ chặn.</summary>
    public static bool IsReportableUser(User user) =>
        user.Role is UserRole.Member or UserRole.Shop && user.Status != UserStatus.Deactivated;

    private async Task<bool> IsParticipantAsync(Conversation c, Guid me, CancellationToken ct)
    {
        if (c.User1Id == me || c.User2Id == me)
        {
            return true;
        }

        return c.ShopId is { } shopId && (await shops.GetAsync(shopId, ct))?.OwnerUserId == me;
    }

    private async Task<ReportTargetDto> DescribeTargetAsync(Report report, CancellationToken ct)
    {
        var type = Naming.ToSnakeCase(report.TargetType.ToString());
        ReportTargetDto Gone() => new(type, report.TargetId, false, null, null);
        switch (report.TargetType)
        {
            case ReportTargetType.User:
                var user = await users.GetAsync(report.TargetId, ct);
                return user is null ? Gone() : new(type, user.Id, true, user.FullName, Naming.ToSnakeCase(user.Status.ToString()));
            case ReportTargetType.Post:
                var post = await social.GetPostIncludingDeletedForUpdateAsync(report.TargetId, ct);
                return post is null
                    ? Gone()
                    : new(type, post.Id, true, Excerpt(post.Content), post.DeletedAt is not null ? "deleted" : Naming.ToSnakeCase(post.Status.ToString()));
            case ReportTargetType.Comment:
                var comment = await social.GetCommentIncludingDeletedAsync(report.TargetId, ct);
                return comment is null ? Gone() : new(type, comment.Id, true, Excerpt(comment.Content), comment.DeletedAt is not null ? "deleted" : "visible");
            case ReportTargetType.Place:
                var place = (await places.GetManyAsync([report.TargetId], ct)).FirstOrDefault();
                return place is null ? Gone() : new(type, place.Id, true, $"{place.Name} – {place.Address}", Naming.ToSnakeCase(place.Status.ToString()));
            case ReportTargetType.Message:
                var message = await messaging.GetMessageAsync(report.TargetId, ct);
                return message is null ? Gone() : new(type, message.Id, true, Excerpt(message.Content), message.DeletedAt is not null ? "deleted" : "visible");
            default:
                var booking = await bookings.GetDetailsAsync(report.TargetId, ct);
                return booking is null
                    ? Gone()
                    : new(type, booking.Booking.Id, true,
                        $"{booking.Shop.BusinessName}, {booking.Booking.BookingTime:yyyy-MM-dd HH:mm} UTC, {booking.Booking.PartySize} người, khách {booking.Customer.FullName}",
                        Naming.ToSnakeCase(booking.Booking.Status.ToString()));
        }
    }

    private async Task<OffenderDto?> OffenderAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.GetAsync(userId, ct);
        if (user is null)
        {
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var noShowDays = await settings.GetRequiredAsync<int>(SettingKeys.NoShowWindowDays, ct);
        var cancelDays = await settings.GetRequiredAsync<int>(SettingKeys.ShopCancelWindowDays, ct);
        return new OffenderDto(
            ProfileCardBuilder.ToLite(user),
            Naming.ToSnakeCase(user.Role.ToString()),
            Naming.ToSnakeCase(user.Status.ToString()),
            await violations.CountAsync(userId, ct),
            await moderation.CountNoShowsAsync(userId, now.AddDays(-noShowDays), ct),
            await moderation.CountShopCancellationsAsync(userId, now.AddDays(-cancelDays), ct));
    }

    /// <summary>BR-MSG-07: chỉ tin bị báo cáo và 5 tin trước, 5 tin sau. BR-BKG-12: đơn đặt chỗ kèm cuộc trò chuyện khách – quán.</summary>
    private async Task<IReadOnlyList<ContextMessageDto>> ContextAsync(Report report, CancellationToken ct)
    {
        IReadOnlyList<Message> messages = [];
        if (report.TargetType == ReportTargetType.Message)
        {
            messages = await messaging.GetMessageWithContextAsync(report.TargetId, MessageContextSize, ct);
        }
        else if (report.TargetType == ReportTargetType.Booking && await bookings.GetDetailsAsync(report.TargetId, ct) is { } booking
                 && await messaging.FindShopAsync(booking.Booking.UserId, booking.Shop.Id, ct) is { } conversation)
        {
            messages = (await messaging.ListMessagesAsync(conversation.Id, null, null, BookingConversationSize, ct)).Reverse().ToList();
        }

        if (messages.Count == 0)
        {
            return [];
        }

        var senders = (await users.GetManyAsync(messages.Select(m => m.SenderId).Distinct().ToList(), ct)).ToDictionary(u => u.Id);
        return messages.Select(m => new ContextMessageDto(
            m.Id, m.SenderId, senders.TryGetValue(m.SenderId, out var u) ? u.FullName : string.Empty, m.Content,
            m.DeletedAt is not null, m.Id == report.TargetId, m.CreatedAt)).ToList();
    }

    private async Task<IReadOnlyDictionary<Guid, User>> ReportersAsync(IReadOnlyList<Report> reports, CancellationToken ct)
    {
        var ids = reports.Where(r => r.ReporterId is not null).Select(r => r.ReporterId!.Value).Distinct().ToList();
        return ids.Count == 0 ? new Dictionary<Guid, User>() : (await users.GetManyAsync(ids, ct)).ToDictionary(u => u.Id);
    }

    private static AdminReportDto ToAdminDto(Report r, IReadOnlyDictionary<Guid, User> reporters) => new(
        r.Id, Naming.ToSnakeCase(r.Source.ToString()), Naming.ToSnakeCase(r.TargetType.ToString()), r.TargetId, r.Reason,
        Naming.ToSnakeCase(r.Status.ToString()),
        r.ReporterId is { } id && reporters.TryGetValue(id, out var u) ? ProfileCardBuilder.ToLite(u) : null,
        r.ResolutionNote, r.HandledBy, r.CreatedAt, r.ResolvedAt);

    private static MyReportDto ToMyDto(Report r) => new(
        r.Id, Naming.ToSnakeCase(r.TargetType.ToString()), r.TargetId, r.Reason, Naming.ToSnakeCase(r.Status.ToString()),
        r.ResolutionNote, r.CreatedAt, r.ResolvedAt);

    private static ReportTargetType ParseTarget(string type) => Enum.Parse<ReportTargetType>(type, ignoreCase: true);

    private static string? Excerpt(string? text) => text is null ? null : text.Length <= 300 ? text : text[..300];

    private static NotFoundException ReportNotFound() => new("MOD_REPORT_NOT_FOUND", "Không tìm thấy báo cáo.");

    private static NotFoundException TargetGone() => new("MOD_TARGET_NOT_FOUND", "Đối tượng bị báo cáo không còn.");
}
