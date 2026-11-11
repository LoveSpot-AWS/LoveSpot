using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Social;

public sealed record AdminReactionTypeDto(int Id, string Code, string Name, string? IconUrl, bool IsActive, DateTime CreatedAt);

/// <param name="Code">Mã ổn định cho FE (chữ thường, số, gạch dưới), không đổi sau khi tạo.</param>
public sealed record CreateReactionTypeRequest(string Code, string Name, string? IconUrl);

/// <summary>Trường để trống (null) thì giữ nguyên; IconUrl gửi chuỗi rỗng để xóa biểu tượng.</summary>
public sealed record UpdateReactionTypeRequest(string? Name, string? IconUrl);

internal static class ReactionTypeRules
{
    public static bool IsHttpUrl(string? u) =>
        Uri.TryCreate(u, UriKind.Absolute, out var uri) && (uri.Scheme == "https" || uri.Scheme == "http");
}

public sealed class CreateReactionTypeRequestValidator : AbstractValidator<CreateReactionTypeRequest>
{
    public CreateReactionTypeRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50).Matches("^[a-z][a-z0-9_]*$")
            .WithMessage("Mã chỉ gồm chữ thường, số, gạch dưới và bắt đầu bằng chữ.");
        RuleFor(x => x.Name).Must(n => n?.Trim().Length is > 0 and <= 50).WithMessage("Tên từ 1 đến 50 ký tự.");
        RuleFor(x => x.IconUrl).MaximumLength(500).Must(ReactionTypeRules.IsHttpUrl)
            .When(x => !string.IsNullOrEmpty(x.IconUrl)).WithMessage("Biểu tượng phải là URL http hoặc https.");
    }
}

public sealed class UpdateReactionTypeRequestValidator : AbstractValidator<UpdateReactionTypeRequest>
{
    public UpdateReactionTypeRequestValidator()
    {
        RuleFor(x => x.Name).Must(n => n!.Trim().Length is > 0 and <= 50).When(x => x.Name is not null)
            .WithMessage("Tên từ 1 đến 50 ký tự.");
        RuleFor(x => x.IconUrl).MaximumLength(500).Must(ReactionTypeRules.IsHttpUrl)
            .When(x => !string.IsNullOrEmpty(x.IconUrl)).WithMessage("Biểu tượng phải là URL http hoặc https.");
    }
}

public interface IReactionTypeAdminService
{
    Task<IReadOnlyList<AdminReactionTypeDto>> ListAsync(CancellationToken ct);
    Task<AdminReactionTypeDto> CreateAsync(CreateReactionTypeRequest request, CancellationToken ct);
    Task<AdminReactionTypeDto> UpdateAsync(int id, UpdateReactionTypeRequest request, CancellationToken ct);
    Task<AdminReactionTypeDto> SetActiveAsync(int id, bool active, CancellationToken ct);
}

/// <summary>
/// BR-SOC-14: Admin quản lý danh sách loại reaction: thêm, sửa tên và biểu tượng, ngừng dùng hoặc dùng lại; không xóa,
/// vì reaction cũ vẫn trỏ tới loại đó. Loại ngừng dùng không chọn được cho reaction mới (InteractionService chỉ nhận
/// loại đang dùng) và không có trong GET /api/reaction-types.
/// </summary>
public sealed class ReactionTypeAdminService(
    ISocialRepository social,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<CreateReactionTypeRequest> createValidator,
    IValidator<UpdateReactionTypeRequest> updateValidator) : IReactionTypeAdminService
{
    public async Task<IReadOnlyList<AdminReactionTypeDto>> ListAsync(CancellationToken ct) =>
        (await social.GetReactionTypesAsync(activeOnly: false, ct)).Select(ToDto).ToList();

    public async Task<AdminReactionTypeDto> CreateAsync(CreateReactionTypeRequest request, CancellationToken ct)
    {
        await createValidator.ValidateAndThrowAsync(request, ct);
        var type = new ReactionType
        {
            Code = request.Code,
            Name = request.Name.Trim(),
            IconUrl = string.IsNullOrEmpty(request.IconUrl) ? null : request.IconUrl,
            IsActive = true,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        social.AddReactionType(type);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "ix_reaction_types_code")
        {
            throw new ConflictException("SOC_REACTION_CODE_TAKEN", "Mã loại reaction đã có.");
        }

        return ToDto(type);
    }

    public async Task<AdminReactionTypeDto> UpdateAsync(int id, UpdateReactionTypeRequest request, CancellationToken ct)
    {
        await updateValidator.ValidateAndThrowAsync(request, ct);
        var type = await GetAsync(id, ct);
        if (request.Name is not null)
        {
            type.Name = request.Name.Trim();
        }

        if (request.IconUrl is not null)
        {
            type.IconUrl = request.IconUrl.Length == 0 ? null : request.IconUrl;
        }

        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(type);
    }

    /// <summary>Gọi lại khi đã ở trạng thái đó thì không lỗi.</summary>
    public async Task<AdminReactionTypeDto> SetActiveAsync(int id, bool active, CancellationToken ct)
    {
        var type = await GetAsync(id, ct);
        type.IsActive = active;
        await unitOfWork.SaveChangesAsync(ct);
        return ToDto(type);
    }

    private async Task<ReactionType> GetAsync(int id, CancellationToken ct) =>
        await social.GetReactionTypeForUpdateAsync(id, ct)
        ?? throw new NotFoundException("SOC_REACTION_TYPE_NOT_FOUND", "Không tìm thấy loại reaction.");

    private static AdminReactionTypeDto ToDto(ReactionType t) => new(t.Id, t.Code, t.Name, t.IconUrl, t.IsActive, t.CreatedAt);
}
