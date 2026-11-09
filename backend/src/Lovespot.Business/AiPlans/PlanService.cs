using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Relationships;
using Lovespot.Business.Social;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.AiPlans;

public interface IPlanService
{
    Task<PlanDto> CreateAsync(CreatePlanRequest request, CancellationToken ct);
    Task<PageResult<PlanDto>> ListMineAsync(ListPlansQuery query, CancellationToken ct);
    Task<PlanDto> GetAsync(Guid id, CancellationToken ct);
    Task<PageResult<PlanDto>> ListSharedAsync(Guid userId, PageQuery page, CancellationToken ct);
    Task<PlanDto> UpdateAsync(Guid id, UpdatePlanRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
    Task<PlanDto> AddItemAsync(Guid planId, PlanItemRequest request, CancellationToken ct);
    Task<PlanDto> UpdateItemAsync(Guid planId, Guid itemId, UpdatePlanItemRequest request, CancellationToken ct);
    Task<PlanDto> DeleteItemAsync(Guid planId, Guid itemId, CancellationToken ct);
    Task<PlanDto> ReorderItemsAsync(Guid planId, ReorderPlanItemsRequest request, CancellationToken ct);
}

/// <summary>
/// UC-AI-03 Quản lý plan. Plan cá nhân: chỉ người tạo (BR-AI-17). Plan Couple: hai người cùng xem, cùng sửa; Couple kết thúc
/// thì chỉ còn xem (BR-AI-17, BR-MAT-15). Plan đã chia sẻ: người đăng nhập xem được, chỉ đọc, ẩn với người chặn nhau (BR-AI-16).
/// Mọi thay đổi plan chạy dưới khóa của plan, vì hai người trong Couple có thể sửa cùng lúc.
/// </summary>
public sealed class PlanService(
    AiAccess access,
    ICurrentUser currentUser,
    IAiPlansRepository aiPlans,
    IRelationshipRepository relationships,
    IBookingRepository bookings,
    IUserRepository users,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<CreatePlanRequest> createValidator,
    IValidator<UpdatePlanRequest> updateValidator,
    IValidator<PlanItemRequest> itemValidator,
    IValidator<UpdatePlanItemRequest> updateItemValidator,
    IValidator<ListPlansQuery> listValidator,
    IValidator<PageQuery> pageValidator) : IPlanService
{
    /// <summary>Đơn đang hiệu lực của chặng: chưa hủy, chưa bị Shop từ chối (BR-BKG-10).</summary>
    private static readonly BookingStatus[] InactiveBookings = [BookingStatus.Cancelled, BookingStatus.Rejected];

    /// <summary>
    /// Lưu plan (UC-AI-02 bước "lưu", UC-AI-03). Có aiRequestId thì phải là lần gọi tạo plan của chính người dùng, đã có kết quả;
    /// plan ghi generated_by_ai. forCouple thì plan thuộc Couple đang active (BR-AI-17).
    /// </summary>
    public async Task<PlanDto> CreateAsync(CreatePlanRequest request, CancellationToken ct)
    {
        await createValidator.ValidateAndThrowAsync(request, ct);
        var me = access.RequireMember();
        var couple = request.ForCouple ? await access.RequireActiveCoupleAsync(me, ct) : null;

        if (request.AiRequestId is { } aiRequestId)
        {
            var aiRequest = await aiPlans.GetRequestAsync(aiRequestId, ct);
            if (aiRequest is null || aiRequest.UserId != me || aiRequest.Type != AiRequestType.Plan || aiRequest.Response is null)
            {
                throw new AppException("AI_INVALID_REQUEST", "Bản nháp AI không hợp lệ.");
            }
        }

        await EnsurePlacesActiveAsync(request.Items!.Select(i => i.PlaceId).ToList(), ct);

        var now = clock.GetUtcNow().UtcDateTime;
        var plan = new DatePlan
        {
            CreatedBy = me,
            CoupleId = couple?.Id,
            Title = request.Title!.Trim(),
            PlanDate = request.PlanDate,
            GeneratedByAi = request.AiRequestId is not null,
            CreatedAt = now,
        };
        aiPlans.AddPlan(plan);
        var order = 1;
        foreach (var item in request.Items!)
        {
            aiPlans.AddItem(new PlanItem
            {
                PlanId = plan.Id,
                PlaceId = item.PlaceId,
                SortOrder = order++,
                StartTime = item.StartTime,
                Note = Clean(item.Note),
                CreatedAt = now,
            });
        }

        await unitOfWork.SaveChangesAsync(ct);
        return await GetAsync(plan.Id, ct);
    }

    /// <summary>Plan cá nhân và plan Couple (kể cả của Couple đã kết thúc, chỉ xem) của tôi, mới nhất trước.</summary>
    public async Task<PageResult<PlanDto>> ListMineAsync(ListPlansQuery query, CancellationToken ct)
    {
        await listValidator.ValidateAndThrowAsync(query, ct);
        var me = access.RequireMember();
        IReadOnlyList<Guid> coupleIds = query.Scope == "mine" ? [] : await MyCoupleIdsAsync(me, ct);
        var page = new PageQuery(query.Page, query.PageSize);
        var rows = await aiPlans.ListPlansAsync(me, query.Scope != "couple", coupleIds, page.Skip, page.Take, ct);
        var dtos = await BuildAsync(rows.Take(page.PageSize).ToList(), me, ct);
        return new PageResult<PlanDto>(dtos, page.Page, page.PageSize, rows.Count > page.PageSize);
    }

    public async Task<PlanDto> GetAsync(Guid id, CancellationToken ct)
    {
        var plan = await aiPlans.GetPlanAsync(id, ct) ?? throw PlanNotFound();
        var viewer = currentUser.UserId!.Value;
        if (!await IsMemberOfPlanAsync(plan, viewer, ct) && !await CanViewSharedAsync(plan, viewer, ct))
        {
            throw PlanNotFound();
        }

        return (await BuildAsync([plan], viewer, ct))[0];
    }

    /// <summary>BR-AI-16: plan đã chia sẻ ở trang cá nhân người tạo; người đăng nhập xem được, ẩn với người chặn nhau.</summary>
    public async Task<PageResult<PlanDto>> ListSharedAsync(Guid userId, PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var viewer = currentUser.UserId!.Value;
        if (!await CreatorVisibleAsync(userId, viewer, ct))
        {
            return new PageResult<PlanDto>([], page.Page, page.PageSize, false);
        }

        var rows = await aiPlans.ListSharedPlansAsync(userId, page.Skip, page.Take, ct);
        var dtos = await BuildAsync(rows.Take(page.PageSize).ToList(), viewer, ct);
        return new PageResult<PlanDto>(dtos, page.Page, page.PageSize, rows.Count > page.PageSize);
    }

    /// <summary>Sửa tên, ngày. Bật hoặc tắt chia sẻ chỉ người tạo làm được, vì plan hiện ở trang của người tạo (BR-AI-16).</summary>
    public async Task<PlanDto> UpdateAsync(Guid id, UpdatePlanRequest request, CancellationToken ct)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);
        var me = access.RequireMember();
        await EditAsync(id, me, async (plan, _, _) =>
        {
            if (request.Title is { } title)
            {
                plan.Title = title.Trim();
            }

            if (request.ClearPlanDate)
            {
                plan.PlanDate = null;
            }
            else if (request.PlanDate is { } date)
            {
                plan.PlanDate = date;
            }

            if (request.IsShared is { } shared)
            {
                if (plan.CreatedBy != me)
                {
                    throw new ForbiddenException("AI_SHARE_CREATOR_ONLY", "Chỉ người tạo plan được bật hoặc tắt chia sẻ.");
                }

                plan.IsShared = shared;
            }

            await Task.CompletedTask;
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Plan xóa hẳn. Chặng đã từng có đơn đặt chỗ (mọi trạng thái) thì không xóa được (BR-BKG-10, khóa ngoại).</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var me = access.RequireMember();
        await EditAsync(id, me, async (plan, items, c) =>
        {
            if ((await bookings.GetByPlanItemsAsync(items.Select(i => i.Id).ToList(), c)).Count > 0)
            {
                throw ItemHasBooking();
            }

            foreach (var item in items)
            {
                aiPlans.RemoveItem(item);
            }

            await unitOfWork.SaveChangesAsync(c);
            aiPlans.RemovePlan(plan);
        }, ct);
    }

    public async Task<PlanDto> AddItemAsync(Guid planId, PlanItemRequest request, CancellationToken ct)
    {
        await itemValidator.ValidateAndThrowAsync(request, ct);
        var me = access.RequireMember();
        await EditAsync(planId, me, async (plan, items, c) =>
        {
            if (items.Count >= PlanLimits.ItemsMax)
            {
                throw new ConflictException("AI_PLAN_TOO_MANY_ITEMS", $"Plan có tối đa {PlanLimits.ItemsMax} chặng.");
            }

            await EnsurePlacesActiveAsync([request.PlaceId], c);
            aiPlans.AddItem(new PlanItem
            {
                PlanId = plan.Id,
                PlaceId = request.PlaceId,
                SortOrder = items.Count + 1,
                StartTime = request.StartTime,
                Note = Clean(request.Note),
                CreatedAt = clock.GetUtcNow().UtcDateTime,
            });
        }, ct);
        return await GetAsync(planId, ct);
    }

    /// <summary>Đổi giờ, ghi chú luôn được. Đổi địa điểm thì chặng không được có đơn đang hiệu lực (BR-BKG-10: địa điểm phải trùng quán).</summary>
    public async Task<PlanDto> UpdateItemAsync(Guid planId, Guid itemId, UpdatePlanItemRequest request, CancellationToken ct)
    {
        await updateItemValidator.ValidateAndThrowAsync(request, ct);
        var me = access.RequireMember();
        await EditAsync(planId, me, async (_, items, c) =>
        {
            var item = items.FirstOrDefault(i => i.Id == itemId) ?? throw ItemNotFound();
            if (request.PlaceId is { } placeId && placeId != item.PlaceId)
            {
                var itemBookings = await bookings.GetByPlanItemsAsync([item.Id], c);
                if (itemBookings.Any(b => !InactiveBookings.Contains(b.Status)))
                {
                    throw ItemHasBooking();
                }

                await EnsurePlacesActiveAsync([placeId], c);
                item.PlaceId = placeId;
            }

            if (request.ClearStartTime)
            {
                item.StartTime = null;
            }
            else if (request.StartTime is { } time)
            {
                item.StartTime = time;
            }

            if (request.ClearNote)
            {
                item.Note = null;
            }
            else if (request.Note is not null)
            {
                item.Note = Clean(request.Note);
            }
        }, ct);
        return await GetAsync(planId, ct);
    }

    /// <summary>Chặng đã từng có đơn (mọi trạng thái) không xóa được (BR-BKG-10, khóa ngoại). Các chặng sau được đánh số lại.</summary>
    public async Task<PlanDto> DeleteItemAsync(Guid planId, Guid itemId, CancellationToken ct)
    {
        var me = access.RequireMember();
        await EditAsync(planId, me, async (_, items, c) =>
        {
            var item = items.FirstOrDefault(i => i.Id == itemId) ?? throw ItemNotFound();
            if ((await bookings.GetByPlanItemsAsync([item.Id], c)).Count > 0)
            {
                throw ItemHasBooking();
            }

            if (items.Count == 1)
            {
                throw new ConflictException("AI_PLAN_NEEDS_ITEM", "Plan cần ít nhất một chặng; xóa cả plan nếu muốn.");
            }

            aiPlans.RemoveItem(item);
            var order = 1;
            foreach (var rest in items.Where(i => i.Id != itemId).OrderBy(i => i.SortOrder))
            {
                rest.SortOrder = order++;
            }
        }, ct);
        return await GetAsync(planId, ct);
    }

    /// <summary>Danh sách id phải đúng bằng các chặng hiện có của plan.</summary>
    public async Task<PlanDto> ReorderItemsAsync(Guid planId, ReorderPlanItemsRequest request, CancellationToken ct)
    {
        var me = access.RequireMember();
        await EditAsync(planId, me, (_, items, _) =>
        {
            var ids = request.ItemIds ?? [];
            if (ids.Count != items.Count || ids.Distinct().Count() != ids.Count || ids.Any(id => items.All(i => i.Id != id)))
            {
                throw new AppException("AI_INVALID_ORDER", "Danh sách chặng phải gồm đúng các chặng của plan.");
            }

            for (var i = 0; i < ids.Count; i++)
            {
                items.First(x => x.Id == ids[i]).SortOrder = i + 1;
            }

            return Task.CompletedTask;
        }, ct);
        return await GetAsync(planId, ct);
    }

    // ---------- Quyền ----------

    /// <summary>
    /// Chạy một thay đổi dưới khóa của plan. Người sửa: người tạo plan cá nhân, hoặc một trong hai người của Couple đang
    /// active (BR-AI-17). Couple đã kết thúc: chỉ xem (AI_PLAN_READ_ONLY). Người khác: 404.
    /// </summary>
    private async Task EditAsync(
        Guid planId, Guid me, Func<DatePlan, IReadOnlyList<PlanItem>, CancellationToken, Task> change, CancellationToken ct)
    {
        await locks.RunAsync(PairLock.Key("plan", planId, planId), async c =>
        {
            var plan = await aiPlans.GetPlanForUpdateAsync(planId, c) ?? throw PlanNotFound();
            if (!await IsMemberOfPlanAsync(plan, me, c))
            {
                throw PlanNotFound();
            }

            if (!await CanEditAsync(plan, c))
            {
                throw new ConflictException("AI_PLAN_READ_ONLY", "Couple đã kết thúc, plan chung chỉ còn xem.");
            }

            await change(plan, await aiPlans.GetItemsForUpdateAsync(plan.Id, c), c);
            plan.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        }, ct);
    }

    /// <summary>Người tạo plan cá nhân, hoặc một trong hai người của Couple (kể cả Couple đã kết thúc, để xem).</summary>
    private async Task<bool> IsMemberOfPlanAsync(DatePlan plan, Guid userId, CancellationToken ct)
    {
        if (plan.CoupleId is not { } coupleId)
        {
            return plan.CreatedBy == userId;
        }

        var couple = await relationships.GetCoupleForUpdateAsync(coupleId, ct);
        return couple is not null && CoupleRules.Involves(couple, userId);
    }

    private async Task<bool> CanEditAsync(DatePlan plan, CancellationToken ct) =>
        plan.CoupleId is not { } coupleId
        || (await relationships.GetCoupleForUpdateAsync(coupleId, ct))?.Status == CoupleStatus.Active;

    /// <summary>BR-AI-16: plan đã chia sẻ, người tạo còn hiện (BR-SOC-12, BR-ACC-07) và không chặn nhau với người xem.</summary>
    private async Task<bool> CanViewSharedAsync(DatePlan plan, Guid viewer, CancellationToken ct) =>
        plan.IsShared && await CreatorVisibleAsync(plan.CreatedBy, viewer, ct);

    private async Task<bool> CreatorVisibleAsync(Guid creatorId, Guid viewer, CancellationToken ct)
    {
        var creator = await users.GetAsync(creatorId, ct);
        return creator is not null
            && SocialAccess.VisibleAuthorStatuses.Contains(creator.Status)
            && (creatorId == viewer || !await relationships.IsBlockedEitherAsync(creatorId, viewer, ct));
    }

    private async Task<IReadOnlyList<Guid>> MyCoupleIdsAsync(Guid me, CancellationToken ct)
    {
        var couples = new List<Guid>();
        foreach (var status in new[] { CoupleStatus.Active, CoupleStatus.Ended })
        {
            couples.AddRange((await relationships.GetCouplesOfUsersAsync([me], status, ct)).Select(c => c.Id));
        }

        return couples;
    }

    // ---------- Dựng DTO ----------

    private async Task<IReadOnlyList<PlanDto>> BuildAsync(IReadOnlyList<DatePlan> plans, Guid viewer, CancellationToken ct)
    {
        if (plans.Count == 0)
        {
            return [];
        }

        var items = await aiPlans.GetItemsAsync(plans.Select(p => p.Id).ToList(), ct);
        var places = await aiPlans.GetPlacesAsync(items.Select(i => i.PlaceId).Distinct().ToList(), ct);
        var itemBookings = (await bookings.GetByPlanItemsAsync(items.Select(i => i.Id).ToList(), ct))
            .Where(b => !InactiveBookings.Contains(b.Status))
            .GroupBy(b => b.PlanItemId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(b => b.CreatedAt).First());
        var creators = (await users.GetManyAsync(plans.Select(p => p.CreatedBy).Distinct().ToList(), ct)).ToDictionary(u => u.Id);

        var result = new List<PlanDto>();
        foreach (var plan in plans)
        {
            var member = await IsMemberOfPlanAsync(plan, viewer, ct);
            var canEdit = member && await CanEditAsync(plan, ct);
            var planItems = items.Where(i => i.PlanId == plan.Id)
                .OrderBy(i => i.SortOrder)
                .Where(i => places.ContainsKey(i.PlaceId))
                .Select(i => new PlanItemDto(
                    i.Id, i.SortOrder, PlanMapper.ToPlaceDto(places[i.PlaceId]), i.StartTime, i.Note,
                    member && itemBookings.TryGetValue(i.Id, out var b)
                        ? new PlanItemBookingDto(b.Id, Naming.ToSnakeCase(b.Status.ToString()))
                        : null))
                .ToList();
            var creator = creators.TryGetValue(plan.CreatedBy, out var u)
                ? ProfileCardBuilder.ToLite(u)
                : new UserLiteDto(plan.CreatedBy, string.Empty, null);
            result.Add(new PlanDto(
                plan.Id, plan.Title, plan.PlanDate, plan.GeneratedByAi, plan.IsShared, plan.CoupleId, creator, canEdit,
                planItems, plan.CreatedAt, plan.UpdatedAt));
        }

        return result;
    }

    // ---------- Phụ ----------

    private async Task EnsurePlacesActiveAsync(IReadOnlyCollection<Guid> placeIds, CancellationToken ct)
    {
        var found = await aiPlans.GetPlacesAsync(placeIds.Distinct().ToList(), ct);
        if (placeIds.Any(id => !found.TryGetValue(id, out var p) || p.Place.Status != PlaceStatus.Active || p.Place.DeletedAt is not null))
        {
            throw new AppException("AI_INVALID_PLACE", "Địa điểm không tồn tại hoặc chưa hoạt động.");
        }
    }

    private static string? Clean(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    private static NotFoundException PlanNotFound() => new("AI_PLAN_NOT_FOUND", "Không tìm thấy plan.");

    private static NotFoundException ItemNotFound() => new("AI_ITEM_NOT_FOUND", "Không tìm thấy chặng.");

    private static ConflictException ItemHasBooking() =>
        new("AI_ITEM_HAS_BOOKING", "Chặng đã có đơn đặt chỗ, không xóa hoặc đổi địa điểm được.");
}
