using System.Text.RegularExpressions;
using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.External;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Repositories;
using Microsoft.Extensions.Logging;

namespace Lovespot.Business.Places;

/// <summary>Ảnh thật của quán. Url đã ghép Media:BaseUrl (CloudFront), dùng thẳng được trong thẻ img.</summary>
public sealed record PlaceImageDto(Guid Id, string Url, int SortOrder, DateTime CreatedAt);

/// <param name="ContentType">image/jpeg, image/png hoặc image/webp.</param>
/// <param name="Size">Số byte của file, tối đa 5 MB.</param>
/// <param name="RightsConfirmed">Người tải xác nhận ảnh do mình chụp hoặc có quyền sử dụng (BR-PLC-24); phải là true.</param>
public sealed record CreateImageUploadRequest(string ContentType, long Size, bool RightsConfirmed);

/// <summary>Trình duyệt PUT file tới UploadUrl, header Content-Type đúng bằng ContentType, trước ExpiresAt; rồi gọi xác nhận với Key.</summary>
public sealed record ImageUploadDto(string Key, string UploadUrl, string ContentType, DateTime ExpiresAt);

/// <param name="Key">Key nhận ở bước xin link tải lên.</param>
/// <param name="Size">Số byte đã gửi ở bước xin link; object trên kho ảnh phải đúng bằng.</param>
public sealed record ConfirmImageRequest(string Key, long Size, bool RightsConfirmed);

/// <param name="ImageIds">Mọi ảnh của quán theo thứ tự mới; ảnh đầu tiên là ảnh đại diện.</param>
public sealed record ReorderImagesRequest(IReadOnlyList<Guid> ImageIds);

/// <summary>Quy tắc ảnh quán (BR-PLC-24).</summary>
public static class PlaceImageRules
{
    public const int MaxImages = 10;
    public const long MaxBytes = 5 * 1024 * 1024;
    public static readonly TimeSpan UploadLifetime = TimeSpan.FromMinutes(10);

    /// <summary>Loại file cho phép → phần mở rộng của key.</summary>
    public static readonly IReadOnlyDictionary<string, string> Extensions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
    };

    /// <summary>Key S3: places/&lt;place_id&gt;/&lt;uuid&gt;.&lt;ext&gt;, không dùng tên file người dùng.</summary>
    public static string NewKey(Guid placeId, string contentType) =>
        $"places/{placeId}/{Guid.NewGuid():N}.{Extensions[contentType]}";

    private static readonly Regex KeyPattern = new(@"^places/(?<place>[0-9a-f-]{36})/[0-9a-f]{32}\.(?<ext>jpg|png|webp)$", RegexOptions.CultureInvariant);

    /// <summary>Key do hệ thống cấp cho đúng quán này; trả loại file suy từ phần mở rộng, sai thì null.</summary>
    public static string? ContentTypeOfKey(Guid placeId, string? key)
    {
        if (key is null || KeyPattern.Match(key) is not { Success: true } m || m.Groups["place"].Value != placeId.ToString())
        {
            return null;
        }

        return Extensions.First(e => e.Value == m.Groups["ext"].Value).Key;
    }

    /// <summary>Ảnh nằm trong kho ảnh của Lovespot (lưu key tương đối), không phải URL ngoài cũ.</summary>
    public static bool IsStoredKey(string url) => !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Đổi giá trị place_images.url thành URL hiển thị: key tương đối (ảnh trong kho của Lovespot) ghép với Media:BaseUrl; URL
/// http(s) cũ giữ nguyên.
/// </summary>
public sealed class MediaUrls(MediaOptions options)
{
    public string Resolve(string stored) =>
        PlaceImageRules.IsStoredKey(stored) ? $"{(options.BaseUrl ?? string.Empty).TrimEnd('/')}/{stored.TrimStart('/')}" : stored;

    public string? ResolveOrNull(string? stored) => stored is null ? null : Resolve(stored);
}

public sealed class CreateImageUploadRequestValidator : AbstractValidator<CreateImageUploadRequest>
{
    public CreateImageUploadRequestValidator()
    {
        RuleFor(x => x.ContentType).Must(t => t is not null && PlaceImageRules.Extensions.ContainsKey(t))
            .WithMessage("Chỉ nhận ảnh JPG, PNG hoặc WebP.");
        RuleFor(x => x.Size).InclusiveBetween(1, PlaceImageRules.MaxBytes).WithMessage("Mỗi ảnh tối đa 5 MB.");
        RuleFor(x => x.RightsConfirmed).Equal(true)
            .WithMessage("Cần xác nhận ảnh do bạn chụp hoặc bạn có quyền sử dụng.");
    }
}

public sealed class ConfirmImageRequestValidator : AbstractValidator<ConfirmImageRequest>
{
    public ConfirmImageRequestValidator()
    {
        RuleFor(x => x.Key).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Size).InclusiveBetween(1, PlaceImageRules.MaxBytes).WithMessage("Mỗi ảnh tối đa 5 MB.");
        RuleFor(x => x.RightsConfirmed).Equal(true)
            .WithMessage("Cần xác nhận ảnh do bạn chụp hoặc bạn có quyền sử dụng.");
    }
}

public interface IPlaceImageService
{
    /// <param name="placeId">Quán cần quản lý ảnh; null là quán của Shop đang đăng nhập.</param>
    Task<IReadOnlyList<PlaceImageDto>> ListAsync(Guid? placeId, CancellationToken ct);
    Task<ImageUploadDto> CreateUploadAsync(Guid? placeId, CreateImageUploadRequest request, CancellationToken ct);
    Task<IReadOnlyList<PlaceImageDto>> ConfirmAsync(Guid? placeId, ConfirmImageRequest request, CancellationToken ct);
    Task<IReadOnlyList<PlaceImageDto>> DeleteAsync(Guid? placeId, Guid imageId, CancellationToken ct);
    Task<IReadOnlyList<PlaceImageDto>> ReorderAsync(Guid? placeId, ReorderImagesRequest request, CancellationToken ct);
}

/// <summary>
/// UC-PLC-10, BR-PLC-24: Staff, Admin quản lý ảnh mọi quán; Shop đã duyệt chỉ quán của mình (BR-PLC-15). Ảnh đi thẳng từ trình
/// duyệt lên kho ảnh bằng presigned PUT; chỉ khi xác nhận (object có thật, đúng loại, đúng kích thước) mới ghi place_images.
/// Thêm, xóa, đổi thứ tự đều được trigger ghi nhật ký (audit_place_images) kèm người thực hiện và lý do (BR-ADM).
/// </summary>
public sealed class PlaceImageService(
    IPlaceRepository places,
    IShopRepository shops,
    IMediaStorage storage,
    MediaUrls urls,
    IExclusiveLock locks,
    IAuditActorScope auditActor,
    ICurrentUser currentUser,
    IValidator<CreateImageUploadRequest> uploadValidator,
    IValidator<ConfirmImageRequest> confirmValidator,
    ILogger<PlaceImageService> logger) : IPlaceImageService
{
    public const string RightsReason = "người tải xác nhận ảnh do mình chụp hoặc có quyền sử dụng (BR-PLC-24)";

    private static long LockKey(Guid placeId) => PairLock.Key("place-images", placeId, placeId);

    public async Task<IReadOnlyList<PlaceImageDto>> ListAsync(Guid? placeId, CancellationToken ct) =>
        await ImagesAsync(await PlaceIdAsync(placeId, ct), ct);

    public async Task<ImageUploadDto> CreateUploadAsync(Guid? placeId, CreateImageUploadRequest request, CancellationToken ct)
    {
        await uploadValidator.ValidateAndThrowAsync(request, ct);
        var id = await PlaceIdAsync(placeId, ct);
        if ((await places.GetImagesAsync(id, ct)).Count >= PlaceImageRules.MaxImages)
        {
            throw TooMany();
        }

        var contentType = request.ContentType.ToLowerInvariant();
        var key = PlaceImageRules.NewKey(id, contentType);
        var upload = Storage(() => storage.CreateUpload(key, contentType, PlaceImageRules.UploadLifetime));
        return new ImageUploadDto(key, upload.Url, upload.ContentType, upload.ExpiresAt);
    }

    public async Task<IReadOnlyList<PlaceImageDto>> ConfirmAsync(Guid? placeId, ConfirmImageRequest request, CancellationToken ct)
    {
        await confirmValidator.ValidateAndThrowAsync(request, ct);
        var id = await PlaceIdAsync(placeId, ct);
        var expectedType = PlaceImageRules.ContentTypeOfKey(id, request.Key)
            ?? throw new AppException("PLC_IMAGE_KEY_INVALID", "Mã ảnh không hợp lệ cho quán này.");

        var info = await StorageAsync(() => storage.GetInfoAsync(request.Key, ct))
            ?? throw new AppException("PLC_IMAGE_NOT_UPLOADED", "Chưa thấy ảnh trên kho ảnh. Tải lên rồi xác nhận lại.");
        if (info.Size != request.Size || info.Size > PlaceImageRules.MaxBytes
            || !string.Equals(info.ContentType, expectedType, StringComparison.OrdinalIgnoreCase))
        {
            // File không đúng như đã khai (kích thước, loại): xóa khỏi kho, không ghi.
            await StorageAsync(() => storage.DeleteAsync(request.Key, ct));
            throw new AppException("PLC_IMAGE_MISMATCH", "Ảnh tải lên không đúng loại hoặc kích thước đã khai (tối đa 5 MB). Hãy tải lại.");
        }

        // Lý do vào nhật ký được gán khi transaction bắt đầu (AuditActorInterceptor): đặt trước RunAsync.
        auditActor.WithReason($"Thêm ảnh quán; {RightsReason}");
        await locks.RunAsync(LockKey(id), async c =>
        {
            var current = await places.GetImagesForUpdateAsync(id, c);
            if (current.Count >= PlaceImageRules.MaxImages)
            {
                throw TooMany();
            }

            if (await places.ImageUrlExistsAsync(request.Key, c))
            {
                throw new AppException("PLC_IMAGE_ALREADY_CONFIRMED", "Ảnh này đã được thêm.", 409);
            }

            places.AddImages([new PlaceImage
            {
                PlaceId = id,
                Url = request.Key,
                SortOrder = current.Count == 0 ? 0 : current.Max(i => i.SortOrder) + 1,
                CreatedAt = DateTime.UtcNow,
            }]);
        }, ct);

        return await ImagesAsync(id, ct);
    }

    public async Task<IReadOnlyList<PlaceImageDto>> DeleteAsync(Guid? placeId, Guid imageId, CancellationToken ct)
    {
        var id = await PlaceIdAsync(placeId, ct);
        string? removedKey = null;
        auditActor.WithReason("Xóa ảnh quán");
        await locks.RunAsync(LockKey(id), async c =>
        {
            var current = await places.GetImagesForUpdateAsync(id, c);
            var image = current.FirstOrDefault(i => i.Id == imageId)
                ?? throw new NotFoundException("PLC_IMAGE_NOT_FOUND", "Không tìm thấy ảnh.");
            places.RemoveImage(image);
            // Dồn lại thứ tự: ảnh đầu luôn là ảnh đại diện.
            var order = 0;
            foreach (var rest in current.Where(i => i.Id != imageId))
            {
                rest.SortOrder = order++;
            }

            removedKey = PlaceImageRules.IsStoredKey(image.Url) ? image.Url : null;
        }, ct);

        // Xóa object sau khi đã xóa dòng: lỗi ở kho ảnh chỉ để lại file mồ côi, không làm hỏng trang quán.
        if (removedKey is not null)
        {
            try
            {
                await storage.DeleteAsync(removedKey, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogWarning(e, "Không xóa được object {Key} trên kho ảnh; dòng place_images đã xóa.", removedKey);
            }
        }

        return await ImagesAsync(id, ct);
    }

    public async Task<IReadOnlyList<PlaceImageDto>> ReorderAsync(Guid? placeId, ReorderImagesRequest request, CancellationToken ct)
    {
        var id = await PlaceIdAsync(placeId, ct);
        auditActor.WithReason("Đổi thứ tự ảnh quán (ảnh đầu là ảnh đại diện)");
        await locks.RunAsync(LockKey(id), async c =>
        {
            var current = await places.GetImagesForUpdateAsync(id, c);
            var ids = request.ImageIds ?? [];
            if (ids.Count != current.Count || ids.Distinct().Count() != ids.Count || !current.All(i => ids.Contains(i.Id)))
            {
                throw new AppException("PLC_IMAGE_ORDER_INVALID", "Thứ tự phải gồm đúng tất cả ảnh của quán, mỗi ảnh một lần.");
            }

            foreach (var image in current)
            {
                image.SortOrder = ids.ToList().IndexOf(image.Id);
            }
        }, ct);

        return await ImagesAsync(id, ct);
    }

    private async Task<IReadOnlyList<PlaceImageDto>> ImagesAsync(Guid placeId, CancellationToken ct) =>
        (await places.GetImagesAsync(placeId, ct))
            .Select(i => new PlaceImageDto(i.Id, urls.Resolve(i.Url), i.SortOrder, i.CreatedAt)).ToList();

    /// <summary>Staff, Admin: quán bất kỳ (chưa xóa). Shop: chỉ quán của mình và phải đã được duyệt.</summary>
    private async Task<Guid> PlaceIdAsync(Guid? placeId, CancellationToken ct)
    {
        if (currentUser.Role is Roles.Staff or Roles.Admin && placeId is { } id)
        {
            _ = await places.GetByIdAsync(id, ct) ?? throw PlaceService.NotFound();
            return id;
        }

        if (currentUser.Role == Roles.Shop && placeId is null && currentUser.UserId is { } userId)
        {
            var shop = await shops.GetByOwnerAsync(userId, ct);
            return shop is { Status: ShopStatus.Approved }
                ? shop.PlaceId
                : throw new ForbiddenException("PLC_SHOP_NOT_APPROVED", "Chỉ Shop đã được duyệt mới quản lý được ảnh quán.");
        }

        throw new ForbiddenException("PLC_IMAGE_FORBIDDEN", "Bạn không có quyền quản lý ảnh của quán này.");
    }

    private static AppException TooMany() =>
        new("PLC_IMAGE_LIMIT", $"Mỗi quán tối đa {PlaceImageRules.MaxImages} ảnh.");

    private static T Storage<T>(Func<T> call)
    {
        try
        {
            return call();
        }
        catch (NotSupportedException)
        {
            throw NotConfigured();
        }
    }

    private static async Task<T> StorageAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (NotSupportedException)
        {
            throw NotConfigured();
        }
    }

    private static async Task StorageAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (NotSupportedException)
        {
            throw NotConfigured();
        }
    }

    private static AppException NotConfigured() =>
        new("PLC_MEDIA_NOT_CONFIGURED", "Kho ảnh chưa được cấu hình. Báo lại quản trị hệ thống.", 503);
}

/// <summary>
/// Kho ảnh giả cho Development (Media:Storage = Fake), cho lớp API dùng ở /api/dev/media (lớp API không tham chiếu thẳng Data
/// Access). Chưa đăng ký kho giả thì Available = false.
/// </summary>
public interface IDevMediaStore
{
    bool Available { get; }
    bool Put(string key, string token, string? contentType, byte[] body);
    (byte[] Body, string ContentType)? Get(string key);
}

public sealed class DevMediaStore(IServiceProvider services) : IDevMediaStore
{
    private FakeMediaStorage? Fake => services.GetService(typeof(FakeMediaStorage)) as FakeMediaStorage;

    public bool Available => Fake is not null;

    public bool Put(string key, string token, string? contentType, byte[] body) => Fake?.Put(key, token, contentType, body) ?? false;

    public (byte[] Body, string ContentType)? Get(string key) => Fake?.Get(key);
}
