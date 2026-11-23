using FluentValidation;
using Lovespot.Business.Relationships;

namespace Lovespot.Business.AiPlans;

// ---------- DTO ----------

public sealed record AiPlaceDto(
    Guid Id, string Name, string Address, string Category, int? PriceMin, int? PriceMax, decimal Lat, decimal Lng,
    IReadOnlyList<string> Tags);

public sealed record SuggestedPlaceDto(AiPlaceDto Place, int Rank, string Reason);

/// <param name="RequestId">Id lần gọi AI (ai_requests).</param>
/// <param name="Fallback">
/// BR-AI-15: true khi đây là gợi ý dự phòng (mô hình ngôn ngữ quá tải hoặc hết hạn mức của nhà cung cấp): vẫn có kết quả, web
/// hiện thông báo cho người dùng.
/// </param>
/// <param name="FallbackReason">
/// Lý do dự phòng AI_service gửi (llm_rate_limited, llm_timeout, llm_http_error, llm_unavailable…); web chỉ hiện câu báo quá tải
/// với ba lý do đầu (quyết định 20/11/2026).
/// </param>
public sealed record PlaceSuggestionsDto(
    Guid RequestId, IReadOnlyList<SuggestedPlaceDto> Places, bool Fallback = false, string? FallbackReason = null);

public sealed record DraftItemDto(AiPlaceDto Place, TimeOnly StartTime, string Note);

/// <param name="RequestId">Gửi lại trong POST /api/plans để plan được ghi là do AI tạo.</param>
/// <param name="Fallback">Như <see cref="PlaceSuggestionsDto.Fallback"/> (BR-AI-15).</param>
/// <param name="FallbackReason">Như <see cref="PlaceSuggestionsDto.FallbackReason"/>.</param>
public sealed record PlanDraftDto(
    Guid RequestId, string Title, DateOnly PlanDate, bool ForCouple, IReadOnlyList<DraftItemDto> Items,
    bool Fallback = false, string? FallbackReason = null);

/// <param name="Status">Trạng thái đơn đặt chỗ đang hiệu lực của chặng (pending, confirmed, done, no_show).</param>
public sealed record PlanItemBookingDto(Guid Id, string Status);

/// <param name="Booking">Đơn đang hiệu lực của chặng (BR-BKG-10); chỉ người trong plan thấy.</param>
public sealed record PlanItemDto(
    Guid Id, int SortOrder, AiPlaceDto Place, TimeOnly? StartTime, string? Note, PlanItemBookingDto? Booking);

/// <param name="CoupleId">Có khi là plan chung của Couple.</param>
/// <param name="CanEdit">false khi chỉ xem: plan chia sẻ của người khác, hoặc Couple đã kết thúc (BR-AI-17).</param>
public sealed record PlanDto(
    Guid Id,
    string Title,
    DateOnly? PlanDate,
    bool GeneratedByAi,
    bool IsShared,
    Guid? CoupleId,
    UserLiteDto CreatedBy,
    bool CanEdit,
    IReadOnlyList<PlanItemDto> Items,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

// ---------- Request ----------

/// <summary>Khung bản đồ; bỏ trống là không giới hạn khu vực.</summary>
public sealed record MapArea(decimal MinLat, decimal MaxLat, decimal MinLng, decimal MaxLng);

/// <param name="BudgetMax">Ngân sách mỗi người (VND): chỉ lấy địa điểm có giá thấp nhất không vượt mức này.</param>
/// <param name="ForCouple">Gợi ý cho Couple: dùng sở thích của cả hai người (BR-AI-06).</param>
/// <param name="Limit">Số địa điểm, 1–10.</param>
/// <param name="Interests">Sở thích nhập tay của Guest (BR-AI-19); Member dùng sở thích trong hồ sơ, bỏ qua trường này.</param>
public sealed record PlaceSuggestionRequest(
    MapArea? Area,
    int? BudgetMax,
    IReadOnlyList<int>? CategoryIds,
    IReadOnlyList<int>? TagIds,
    bool ForCouple,
    string? Note,
    int Limit = 5,
    IReadOnlyList<string>? Interests = null);

/// <param name="Stops">Số chặng, 2–5.</param>
/// <param name="StartTime">Giờ bắt đầu (giờ Việt Nam); bỏ trống là 18:00.</param>
/// <param name="Interests">Sở thích nhập tay của Guest (BR-AI-19); Member dùng sở thích trong hồ sơ, bỏ qua trường này.</param>
public sealed record PlanGenerationRequest(
    DateOnly PlanDate,
    MapArea? Area,
    int? BudgetMax,
    IReadOnlyList<int>? CategoryIds,
    int Stops,
    TimeOnly? StartTime,
    bool ForCouple,
    string? Note,
    IReadOnlyList<string>? Interests = null);

public sealed record PlanItemRequest(Guid PlaceId, TimeOnly? StartTime, string? Note);

/// <param name="ForCouple">Plan chung của Couple đang active (BR-AI-17).</param>
/// <param name="AiRequestId">Lần gọi AI tạo bản nháp (POST /api/ai/plans); có thì plan ghi generated_by_ai.</param>
public sealed record CreatePlanRequest(
    string? Title, DateOnly? PlanDate, bool ForCouple, Guid? AiRequestId, IReadOnlyList<PlanItemRequest>? Items);

/// <summary>Trường null thì giữ nguyên. ClearPlanDate = true để bỏ ngày.</summary>
public sealed record UpdatePlanRequest(string? Title, DateOnly? PlanDate, bool ClearPlanDate = false, bool? IsShared = null);

/// <summary>Trường null thì giữ nguyên. ClearStartTime, ClearNote để xóa.</summary>
public sealed record UpdatePlanItemRequest(
    Guid? PlaceId, TimeOnly? StartTime, string? Note, bool ClearStartTime = false, bool ClearNote = false);

public sealed record ReorderPlanItemsRequest(IReadOnlyList<Guid>? ItemIds);

/// <param name="Scope">"mine" (plan cá nhân), "couple" (plan chung của Couple); bỏ trống là cả hai.</param>
public sealed record ListPlansQuery(string? Scope = null, int Page = 1, int PageSize = 20);

// ---------- Validation ----------

internal static class PlanLimits
{
    public const int TitleMax = 200;
    public const int NoteMax = 500;
    public const int ItemsMax = 10;
    public const int AiNoteMax = 500;
    public const int InterestsMax = 20;
    public const int InterestMaxLength = 50;
}

internal static class InterestRules
{
    public static bool Valid(IReadOnlyList<string>? interests) =>
        interests is null
        || interests.Count <= PlanLimits.InterestsMax
        && interests.All(i => i is not null && i.Trim().Length is >= 1 and <= PlanLimits.InterestMaxLength);

    public const string Message = "Tối đa 20 sở thích, mỗi sở thích 1–50 ký tự.";
}

public sealed class MapAreaValidator : AbstractValidator<MapArea>
{
    public MapAreaValidator()
    {
        RuleFor(x => x.MinLat).InclusiveBetween(-90, 90);
        RuleFor(x => x.MaxLat).InclusiveBetween(-90, 90).GreaterThanOrEqualTo(x => x.MinLat);
        RuleFor(x => x.MinLng).InclusiveBetween(-180, 180);
        RuleFor(x => x.MaxLng).InclusiveBetween(-180, 180).GreaterThanOrEqualTo(x => x.MinLng);
    }
}

public sealed class PlaceSuggestionRequestValidator : AbstractValidator<PlaceSuggestionRequest>
{
    public PlaceSuggestionRequestValidator()
    {
        RuleFor(x => x.Area!).SetValidator(new MapAreaValidator()).When(x => x.Area is not null);
        RuleFor(x => x.BudgetMax).GreaterThan(0).When(x => x.BudgetMax is not null);
        RuleFor(x => x.Note).MaximumLength(PlanLimits.AiNoteMax);
        RuleFor(x => x.Limit).InclusiveBetween(1, 10);
        RuleFor(x => x.CategoryIds).Must(c => c is null || c.Count <= 20);
        RuleFor(x => x.TagIds).Must(t => t is null || t.Count <= 20);
        RuleFor(x => x.Interests).Must(InterestRules.Valid).WithMessage(InterestRules.Message);
    }
}

public sealed class PlanGenerationRequestValidator : AbstractValidator<PlanGenerationRequest>
{
    public PlanGenerationRequestValidator()
    {
        RuleFor(x => x.Area!).SetValidator(new MapAreaValidator()).When(x => x.Area is not null);
        RuleFor(x => x.BudgetMax).GreaterThan(0).When(x => x.BudgetMax is not null);
        RuleFor(x => x.Note).MaximumLength(PlanLimits.AiNoteMax);
        RuleFor(x => x.Stops).InclusiveBetween(2, 5).WithMessage("AI tạo plan 2–5 chặng.");
        RuleFor(x => x.CategoryIds).Must(c => c is null || c.Count <= 20);
        RuleFor(x => x.Interests).Must(InterestRules.Valid).WithMessage(InterestRules.Message);
    }
}

public sealed class PlanItemRequestValidator : AbstractValidator<PlanItemRequest>
{
    public PlanItemRequestValidator()
    {
        RuleFor(x => x.PlaceId).NotEmpty();
        RuleFor(x => x.Note).MaximumLength(PlanLimits.NoteMax);
    }
}

public sealed class CreatePlanRequestValidator : AbstractValidator<CreatePlanRequest>
{
    public CreatePlanRequestValidator()
    {
        RuleFor(x => x.Title).Must(t => t is not null && t.Trim().Length is >= 1 and <= PlanLimits.TitleMax)
            .WithMessage($"Tên plan từ 1 đến {PlanLimits.TitleMax} ký tự.");
        RuleFor(x => x.Items).Must(i => i is { Count: >= 1 and <= PlanLimits.ItemsMax })
            .WithMessage($"Plan có 1 đến {PlanLimits.ItemsMax} chặng.");
        RuleForEach(x => x.Items).SetValidator(new PlanItemRequestValidator());
    }
}

public sealed class UpdatePlanRequestValidator : AbstractValidator<UpdatePlanRequest>
{
    public UpdatePlanRequestValidator() =>
        RuleFor(x => x.Title).Must(t => t!.Trim().Length is >= 1 and <= PlanLimits.TitleMax).When(x => x.Title is not null)
            .WithMessage($"Tên plan từ 1 đến {PlanLimits.TitleMax} ký tự.");
}

public sealed class UpdatePlanItemRequestValidator : AbstractValidator<UpdatePlanItemRequest>
{
    public UpdatePlanItemRequestValidator() => RuleFor(x => x.Note).MaximumLength(PlanLimits.NoteMax);
}

public sealed class ListPlansQueryValidator : AbstractValidator<ListPlansQuery>
{
    public ListPlansQueryValidator()
    {
        RuleFor(x => x.Scope).Must(s => s is null or "mine" or "couple").WithMessage("Scope là mine hoặc couple.");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}
