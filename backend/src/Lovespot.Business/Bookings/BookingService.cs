using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Places;
using Lovespot.Business.Notifications;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Bookings;

public interface IBookingService
{
    Task<BookingDto> CreateAsync(CreateBookingRequest request, CancellationToken ct);
    Task<PageResult<BookingDto>> ListMineAsync(MyBookingsQuery query, CancellationToken ct);
    Task<BookingDto> GetAsync(Guid id, CancellationToken ct);
    Task<BookingDto> CancelAsync(Guid id, CancelBookingRequest request, CancellationToken ct);
    Task<PageResult<BookingDto>> ListForShopAsync(ShopBookingsQuery query, CancellationToken ct);
    Task<BookingDto> ConfirmAsync(Guid id, ConfirmBookingRequest request, CancellationToken ct);
    Task<BookingDto> RejectAsync(Guid id, RejectBookingRequest request, CancellationToken ct);
    Task<BookingDto> ShopCancelAsync(Guid id, ShopCancelBookingRequest request, CancellationToken ct);
    Task<BookingDto> MarkDoneAsync(Guid id, CancellationToken ct);
    Task<BookingDto> MarkNoShowAsync(Guid id, CancellationToken ct);
}

/// <summary>
/// UC-BKG-01..05. Mỗi thay đổi trạng thái chạy dưới khóa của đơn (khách hủy và Shop xác nhận cùng lúc thì chỉ một bên thành công)
/// và gửi booking_update cho bên còn lại (BR-BKG-13). Lovespot không thu, giữ hay hoàn cọc (BR-BKG-04).
/// </summary>
public sealed class BookingService(
    ICurrentUser currentUser,
    IBookingRepository bookings,
    IShopRepository shops,
    IRelationshipRepository relationships,
    IAiPlansRepository aiPlans,
    ISystemSettings settings,
    INotifier notifier,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    Lovespot.Business.Places.MediaUrls urls,
    IValidator<CreateBookingRequest> createValidator,
    IValidator<CancelBookingRequest> cancelValidator,
    IValidator<RejectBookingRequest> rejectValidator,
    IValidator<ShopCancelBookingRequest> shopCancelValidator,
    IValidator<MyBookingsQuery> myValidator,
    IValidator<ShopBookingsQuery> shopValidator) : IBookingService
{
    // ---------- Khách ----------

    /// <summary>
    /// UC-BKG-01. BR-BKG-01: Member active, quán có Shop đã duyệt. BR-MAT-24: chặn nhau với chủ quán thì không đặt được
    /// (BKG_SHOP_NOT_FOUND, như không thấy trang Shop). BR-BKG-17: giờ hẹn trong khoảng cho phép. BR-BKG-03: mức cọc tính và
    /// chốt lúc đặt. BR-BKG-10: đặt từ chặng plan thì địa điểm phải trùng và chặng chưa có đơn đang hiệu lực.
    /// </summary>
    public async Task<BookingDto> CreateAsync(CreateBookingRequest request, CancellationToken ct)
    {
        await createValidator.ValidateAndThrowAsync(request, ct);
        var me = RequireMember();
        var shop = await GetBookableShopAsync(request.ShopId, me, ct);
        var bookingTime = request.BookingTime.ToUniversalTime();
        await EnsureBookingTimeAsync(bookingTime, ct);

        if (request.PlanItemId is { } itemId)
        {
            await EnsurePlanItemAsync(itemId, me, shop, ct);
        }

        var booking = new Booking
        {
            UserId = me,
            ShopId = shop.Id,
            PlanItemId = request.PlanItemId,
            BookingTime = bookingTime,
            PartySize = request.PartySize,
            DepositAmount = DepositFor(shop, request.PartySize),
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            Status = BookingStatus.Pending,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        bookings.Add(booking);
        await notifier.NotifyAsync(shop.OwnerUserId, me, NotificationType.BookingUpdate, NotificationTargetType.Booking, booking.Id, ct);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ux_bookings_plan_item_open")
        {
            throw ItemAlreadyBooked();
        }

        return await GetAsync(booking.Id, ct);
    }

    public async Task<PageResult<BookingDto>> ListMineAsync(MyBookingsQuery query, CancellationToken ct)
    {
        await myValidator.ValidateAndThrowAsync(query, ct);
        var me = RequireMember();
        var page = new PageQuery(query.Page, query.PageSize);
        var rows = await bookings.ListForCustomerAsync(me, ParseStatus(query.Status), page.Skip, page.Take, ct);
        return await PageAsync(page, rows, ct);
    }

    /// <summary>
    /// Khách của đơn hoặc chủ quán của đơn xem được. Hai bên chặn nhau sau khi đặt thì đơn vẫn còn và vẫn xem được
    /// (BR-MAT-24 chỉ chặn đặt mới); thông báo giữa hai bên không còn gửi (BR-MAT-11).
    /// </summary>
    public async Task<BookingDto> GetAsync(Guid id, CancellationToken ct)
    {
        var me = currentUser.UserId!.Value;
        var details = await bookings.GetDetailsAsync(id, ct);
        if (details is null || (details.Booking.UserId != me && details.Shop.OwnerUserId != me))
        {
            throw BookingNotFound();
        }

        return (await ToDtosAsync([details], ct))[0];
    }

    /// <summary>
    /// UC-BKG-02: khách hủy trước giờ hẹn, khi đơn pending (được hoàn cọc, BR-BKG-07) hoặc confirmed (mất cọc, BR-BKG-08);
    /// hai bên tự chuyển khoản (BR-BKG-04). Shop nhận thông báo. Chặng plan gắn với đơn được đặt lại (BR-BKG-10).
    /// </summary>
    public async Task<BookingDto> CancelAsync(Guid id, CancelBookingRequest request, CancellationToken ct)
    {
        await cancelValidator.ValidateAndThrowAsync(request, ct);
        var me = RequireMember();
        await ChangeAsync(id, b => b.UserId == me, async (booking, shop, now, c) =>
        {
            EnsureStatus(booking, BookingStatus.Pending, BookingStatus.Confirmed);
            EnsureBeforeBookingTime(booking, now);
            booking.Status = BookingStatus.Cancelled;
            booking.CancelledBy = BookingCancelledBy.User;
            booking.CancelledAt = now;
            booking.CancelReason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
            await NotifyAsync(shop.OwnerUserId, me, booking, c);
        }, ct);
        return await GetAsync(id, ct);
    }

    // ---------- Shop ----------

    public async Task<PageResult<BookingDto>> ListForShopAsync(ShopBookingsQuery query, CancellationToken ct)
    {
        await shopValidator.ValidateAndThrowAsync(query, ct);
        var shop = await RequireApprovedShopAsync(ct);
        var page = new PageQuery(query.Page, query.PageSize);
        var rows = await bookings.ListForShopAsync(
            shop.Id, ParseStatus(query.Status), query.From?.ToUniversalTime(), query.To?.ToUniversalTime(), page.Skip, page.Take, ct);
        return await PageAsync(page, rows, ct);
    }

    /// <summary>
    /// UC-BKG-03. BR-BKG-06: xác nhận bất kỳ lúc nào trước giờ hẹn. BR-BKG-05: đơn có cọc thì Shop phải xác nhận đã nhận cọc
    /// (depositReceived = true).
    /// </summary>
    public async Task<BookingDto> ConfirmAsync(Guid id, ConfirmBookingRequest request, CancellationToken ct)
    {
        var shop = await RequireApprovedShopAsync(ct);
        await ChangeAsync(id, b => b.ShopId == shop.Id, async (booking, _, now, c) =>
        {
            EnsureStatus(booking, BookingStatus.Pending);
            EnsureBeforeBookingTime(booking, now);
            if (booking.DepositAmount > 0 && !request.DepositReceived)
            {
                throw new AppException(
                    "BKG_DEPOSIT_NOT_CONFIRMED", "Đơn có cọc: chỉ xác nhận sau khi đã nhận cọc (gửi depositReceived = true).");
            }

            booking.Status = BookingStatus.Confirmed;
            booking.ConfirmedAt = now;
            await NotifyAsync(booking.UserId, shop.OwnerUserId, booking, c);
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>UC-BKG-03. BR-BKG-18: lý do từ chối tùy ý, có thì khách thấy. Chặng plan được đặt lại (BR-BKG-10).</summary>
    public async Task<BookingDto> RejectAsync(Guid id, RejectBookingRequest request, CancellationToken ct)
    {
        await rejectValidator.ValidateAndThrowAsync(request, ct);
        var shop = await RequireApprovedShopAsync(ct);
        await ChangeAsync(id, b => b.ShopId == shop.Id, async (booking, _, now, c) =>
        {
            EnsureStatus(booking, BookingStatus.Pending);
            EnsureBeforeBookingTime(booking, now);
            booking.Status = BookingStatus.Rejected;
            booking.CancelReason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
            await NotifyAsync(booking.UserId, shop.OwnerUserId, booking, c);
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// UC-BKG-04, BR-BKG-14: Shop hủy đơn đã xác nhận trước giờ hẹn, bắt buộc có lý do, khách thấy lý do.
    /// BR-BKG-15: Lovespot không quy định nghĩa vụ hoàn cọc. BR-BKG-16: số lần hủy là căn cứ xử phạt (đếm từ bookings).
    /// </summary>
    public async Task<BookingDto> ShopCancelAsync(Guid id, ShopCancelBookingRequest request, CancellationToken ct)
    {
        await shopCancelValidator.ValidateAndThrowAsync(request, ct);
        var shop = await RequireApprovedShopAsync(ct);
        await ChangeAsync(id, b => b.ShopId == shop.Id, async (booking, _, now, c) =>
        {
            EnsureStatus(booking, BookingStatus.Confirmed);
            EnsureBeforeBookingTime(booking, now);
            booking.Status = BookingStatus.Cancelled;
            booking.CancelledBy = BookingCancelledBy.Shop;
            booking.CancelledAt = now;
            booking.CancelReason = request.Reason!.Trim();
            await NotifyAsync(booking.UserId, shop.OwnerUserId, booking, c);
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>UC-BKG-05, BR-BKG-11: sau giờ hẹn, Shop ghi nhận khách đã đến.</summary>
    public Task<BookingDto> MarkDoneAsync(Guid id, CancellationToken ct) => MarkAttendanceAsync(id, BookingStatus.Done, ct);

    /// <summary>UC-BKG-05, BR-BKG-11: sau giờ hẹn, Shop ghi nhận khách không đến; số lần no_show là căn cứ để Staff cảnh cáo.</summary>
    public Task<BookingDto> MarkNoShowAsync(Guid id, CancellationToken ct) => MarkAttendanceAsync(id, BookingStatus.NoShow, ct);

    private async Task<BookingDto> MarkAttendanceAsync(Guid id, BookingStatus status, CancellationToken ct)
    {
        var shop = await RequireApprovedShopAsync(ct);
        await ChangeAsync(id, b => b.ShopId == shop.Id, async (booking, _, now, c) =>
        {
            EnsureStatus(booking, BookingStatus.Confirmed);
            if (now < booking.BookingTime)
            {
                throw new ConflictException("BKG_BOOKING_NOT_STARTED", "Chỉ ghi nhận khách đến hay không sau giờ hẹn.");
            }

            booking.Status = status;
            await NotifyAsync(booking.UserId, shop.OwnerUserId, booking, c);
        }, ct);
        return await GetAsync(id, ct);
    }

    // ---------- Phụ ----------

    /// <summary>Đổi trạng thái một đơn dưới khóa của đơn. Người gọi không phải một bên của đơn thì 404.</summary>
    private async Task ChangeAsync(
        Guid id, Func<Booking, bool> isParty, Func<Booking, Shop, DateTime, CancellationToken, Task> change, CancellationToken ct)
    {
        await locks.RunAsync(PairLock.Key("booking", id, id), async c =>
        {
            var booking = await bookings.GetForUpdateAsync(id, c);
            if (booking is null || !isParty(booking))
            {
                throw BookingNotFound();
            }

            var shop = await shops.GetAsync(booking.ShopId, c) ?? throw BookingNotFound();
            await change(booking, shop, clock.GetUtcNow().UtcDateTime, c);
        }, ct);
    }

    /// <summary>
    /// BR-BKG-01, BR-PLC-05, BR-PLC-16: Shop đã duyệt, địa điểm đang hoạt động (bị ẩn thì không nhận đơn mới), chủ quán không tự khóa (BR-ACC-07); BR-MAT-24: không chặn nhau.
    /// Các trường hợp này trả cùng BKG_SHOP_NOT_FOUND. Chủ quán bị khóa có thời hạn hoặc bị ban: BKG_SHOP_UNAVAILABLE.
    /// </summary>
    private async Task<Shop> GetBookableShopAsync(Guid shopId, Guid me, CancellationToken ct)
    {
        var shop = await shops.GetAsync(shopId, ct);
        var cards = shop is null ? null : await shops.GetCardsAsync([shop.Id], ct);
        var place = shop is null ? null : (await aiPlans.GetPlacesAsync([shop.PlaceId], ct)).GetValueOrDefault(shop.PlaceId);
        if (shop is not { Status: ShopStatus.Approved }
            || cards is null || !cards.TryGetValue(shop.Id, out var card) || card.OwnerStatus == UserStatus.Deactivated
            || place is null || !PlaceVisibility.AcceptsNewBookings(place.Place.Status) || place.Place.DeletedAt is not null
            || await relationships.IsBlockedEitherAsync(me, shop.OwnerUserId, ct))
        {
            throw new NotFoundException("BKG_SHOP_NOT_FOUND", "Không tìm thấy quán nhận đặt chỗ.");
        }

        if (card.OwnerStatus != UserStatus.Active)
        {
            throw new ConflictException("BKG_SHOP_UNAVAILABLE", "Quán tạm thời không nhận đặt chỗ.");
        }

        return shop;
    }

    /// <summary>BR-BKG-17: giờ hẹn sau thời điểm đặt ít nhất bookings.min_lead_minutes, không quá bookings.max_advance_days.</summary>
    private async Task EnsureBookingTimeAsync(DateTime bookingTime, CancellationToken ct)
    {
        var minLead = await settings.GetRequiredAsync<int>(SettingKeys.BookingMinLeadMinutes, ct);
        var maxDays = await settings.GetRequiredAsync<int>(SettingKeys.BookingMaxAdvanceDays, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var earliest = now.AddMinutes(minLead);
        var latest = now.AddDays(maxDays);
        if (bookingTime < earliest || bookingTime > latest)
        {
            throw new AppException(
                "BKG_INVALID_TIME", $"Giờ hẹn phải sau lúc đặt ít nhất {minLead} phút và không quá {maxDays} ngày tới.", 400,
                new Dictionary<string, object?> { ["earliest"] = earliest, ["latest"] = latest });
        }
    }

    /// <summary>
    /// BR-BKG-10: chặng thuộc plan mà khách đang sửa được (plan cá nhân của mình, hoặc plan Couple khi Couple còn active, BR-AI-17);
    /// địa điểm của chặng trùng địa điểm của Shop; chặng chưa có đơn đang hiệu lực (unique index chặn thêm khi đặt cùng lúc).
    /// </summary>
    private async Task EnsurePlanItemAsync(Guid itemId, Guid me, Shop shop, CancellationToken ct)
    {
        var item = await aiPlans.GetItemAsync(itemId, ct);
        var plan = item is null ? null : await aiPlans.GetPlanAsync(item.PlanId, ct);
        if (item is null || plan is null)
        {
            throw PlanItemNotFound();
        }

        if (plan.CoupleId is { } coupleId)
        {
            var couple = await relationships.GetCoupleForUpdateAsync(coupleId, ct);
            if (couple is null || !CoupleRules.Involves(couple, me))
            {
                throw PlanItemNotFound();
            }

            if (couple.Status != CoupleStatus.Active)
            {
                throw new ConflictException("BKG_PLAN_READ_ONLY", "Couple đã kết thúc, plan chung chỉ còn xem.");
            }
        }
        else if (plan.CreatedBy != me)
        {
            throw PlanItemNotFound();
        }

        if (item.PlaceId != shop.PlaceId)
        {
            throw new AppException("BKG_PLACE_MISMATCH", "Địa điểm của chặng không trùng quán đặt chỗ.");
        }

        if ((await bookings.GetByPlanItemsAsync([item.Id], ct)).Any(b => b.Status is not (BookingStatus.Cancelled or BookingStatus.Rejected)))
        {
            throw ItemAlreadyBooked();
        }
    }

    /// <summary>BR-BKG-02, BR-BKG-03: tắt cọc thì 0; cố định mỗi đơn; hoặc theo số người.</summary>
    public static int DepositFor(Shop shop, int partySize) =>
        !shop.DepositRequired || shop.DepositAmount is not { } amount
            ? 0
            : shop.DepositType == DepositType.PerPerson ? amount * partySize : amount;

    /// <summary>Hướng xử lý cọc khi đơn bị hủy, chỉ để hiển thị (BR-BKG-07, BR-BKG-08, BR-BKG-15, BR-MAT-29).</summary>
    public static string? DepositNoteFor(Booking b) =>
        b.DepositAmount <= 0 || b.Status != BookingStatus.Cancelled
            ? null
            : b.CancelledBy switch
            {
                BookingCancelledBy.User => b.ConfirmedAt is null ? "refundable" : "forfeited",
                BookingCancelledBy.Shop => "by_agreement",
                // BR-MAT-29: hệ thống hủy trước giờ hẹn vì khách và Shop chặn nhau; cọc do hai bên thỏa thuận (BR-BKG-04).
                // Tự đóng đơn quá giờ (BR-BKG-09) xảy ra sau giờ hẹn nên không có ghi chú.
                BookingCancelledBy.System when b.CancelledAt < b.BookingTime => "by_agreement",
                _ => null,
            };

    private async Task NotifyAsync(Guid recipient, Guid actor, Booking booking, CancellationToken ct) =>
        await notifier.NotifyAsync(recipient, actor, NotificationType.BookingUpdate, NotificationTargetType.Booking, booking.Id, ct);

    private async Task<PageResult<BookingDto>> PageAsync(PageQuery page, IReadOnlyList<BookingDetails> rows, CancellationToken ct)
    {
        var dtos = await ToDtosAsync(rows.Take(page.PageSize).ToList(), ct);
        return new PageResult<BookingDto>(dtos, page.Page, page.PageSize, rows.Count > page.PageSize);
    }

    private async Task<IReadOnlyList<BookingDto>> ToDtosAsync(IReadOnlyList<BookingDetails> rows, CancellationToken ct)
    {
        var cards = rows.Count == 0 ? new Dictionary<Guid, ShopCard>() : await shops.GetCardsAsync(rows.Select(r => r.Shop.Id).Distinct().ToList(), ct);
        return rows.Select(r => new BookingDto(
            r.Booking.Id,
            Naming.ToSnakeCase(r.Booking.Status.ToString()),
            r.Booking.BookingTime,
            r.Booking.PartySize,
            r.Booking.Note,
            r.Booking.DepositAmount,
            DepositNoteFor(r.Booking),
            new BookingShopDto(r.Shop.Id, r.Shop.BusinessName, urls.ResolveOrNull(cards.GetValueOrDefault(r.Shop.Id)?.ImageUrl), r.Place.Id, r.Place.Name, r.Place.Address),
            new BookingCustomerDto(r.Customer.Id, r.Customer.FullName, r.Customer.AvatarUrl),
            r.Booking.PlanItemId,
            r.Booking.CancelledBy is { } by ? Naming.ToSnakeCase(by.ToString()) : null,
            r.Booking.CancelReason,
            r.Booking.ConfirmedAt,
            r.Booking.CancelledAt,
            r.Booking.CreatedAt)).ToList();
    }

    /// <summary>BR-BKG-01: chỉ Member đặt chỗ.</summary>
    private Guid RequireMember() => currentUser.Role == Roles.Member
        ? currentUser.UserId!.Value
        : throw new ForbiddenException("BKG_MEMBER_ONLY", "Chỉ Member đặt chỗ được.");

    /// <summary>API của Shop: tài khoản Shop có Shop đã duyệt.</summary>
    private async Task<Shop> RequireApprovedShopAsync(CancellationToken ct)
    {
        var shop = currentUser.Role == Roles.Shop ? await shops.GetByOwnerAsync(currentUser.UserId!.Value, ct) : null;
        return shop is { Status: ShopStatus.Approved }
            ? shop
            : throw new ForbiddenException("BKG_SHOP_NOT_APPROVED", "Shop cần được duyệt để quản lý đơn đặt chỗ.");
    }

    private static void EnsureStatus(Booking booking, params BookingStatus[] allowed)
    {
        if (!allowed.Contains(booking.Status))
        {
            throw new ConflictException(
                "BKG_INVALID_STATUS", "Đơn không ở trạng thái cho phép thao tác này.",
                new Dictionary<string, object?> { ["bookingStatus"] = Naming.ToSnakeCase(booking.Status.ToString()) });
        }
    }

    /// <summary>BR-BKG-09, BR-BKG-14: các thao tác này chỉ làm trước giờ hẹn.</summary>
    private static void EnsureBeforeBookingTime(Booking booking, DateTime now)
    {
        if (now >= booking.BookingTime)
        {
            throw new ConflictException("BKG_BOOKING_TIME_PASSED", "Đã qua giờ hẹn.");
        }
    }

    private static BookingStatus? ParseStatus(string? status) => status switch
    {
        null => null,
        "no_show" => BookingStatus.NoShow,
        _ => Enum.Parse<BookingStatus>(status, ignoreCase: true),
    };

    private static NotFoundException BookingNotFound() => new("BKG_BOOKING_NOT_FOUND", "Không tìm thấy đơn đặt chỗ.");

    private static NotFoundException PlanItemNotFound() => new("BKG_PLAN_ITEM_NOT_FOUND", "Không tìm thấy chặng plan.");

    private static ConflictException ItemAlreadyBooked() =>
        new("BKG_ITEM_ALREADY_BOOKED", "Chặng này đã có đơn đặt chỗ đang hiệu lực.");
}

/// <summary>UC-BKG-06, BR-BKG-09: đơn pending quá giờ hẹn thì hệ thống tự đóng; khách nhận thông báo (không có người gây ra).</summary>
public sealed class BookingMaintenance(IBookingRepository bookings, INotifier notifier, TimeProvider clock)
{
    private const int BatchSize = 200;

    public async Task<int> CloseOverduePendingAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var due = await bookings.GetDueForUpdateAsync(BookingStatus.Pending, now, BatchSize, ct);
        foreach (var booking in due)
        {
            booking.Status = BookingStatus.Cancelled;
            booking.CancelledBy = BookingCancelledBy.System;
            booking.CancelledAt = now;
            await notifier.NotifyAsync(booking.UserId, null, NotificationType.BookingUpdate, NotificationTargetType.Booking, booking.Id, ct);
        }

        return due.Count;
    }
}
