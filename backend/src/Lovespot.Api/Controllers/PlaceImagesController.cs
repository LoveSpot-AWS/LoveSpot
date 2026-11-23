using Lovespot.Api.Auth;
using Lovespot.Business.Places;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <summary>
/// UC-PLC-10, BR-PLC-24: Staff, Admin quản lý ảnh mọi quán trên web quản trị. Tải ảnh: (1) POST uploads lấy link presigned PUT,
/// (2) trình duyệt PUT file thẳng lên kho ảnh, (3) POST xác nhận với key; chỉ bước 3 mới ghi place_images.
/// </summary>
[ApiController]
[Route("api/admin/places/{placeId:guid}/images")]
[Authorize(Policy = Policies.StaffOrAdmin)]
public sealed class AdminPlaceImagesController(IPlaceImageService images) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<PlaceImageDto>> List(Guid placeId, CancellationToken ct) => images.ListAsync(placeId, ct);

    [HttpPost("uploads")]
    public Task<ImageUploadDto> CreateUpload(Guid placeId, CreateImageUploadRequest request, CancellationToken ct) =>
        images.CreateUploadAsync(placeId, request, ct);

    [HttpPost]
    public Task<IReadOnlyList<PlaceImageDto>> Confirm(Guid placeId, ConfirmImageRequest request, CancellationToken ct) =>
        images.ConfirmAsync(placeId, request, ct);

    [HttpPut("order")]
    public Task<IReadOnlyList<PlaceImageDto>> Reorder(Guid placeId, ReorderImagesRequest request, CancellationToken ct) =>
        images.ReorderAsync(placeId, request, ct);

    [HttpDelete("{imageId:guid}")]
    public Task<IReadOnlyList<PlaceImageDto>> Delete(Guid placeId, Guid imageId, CancellationToken ct) =>
        images.DeleteAsync(placeId, imageId, ct);
}

/// <summary>UC-PLC-10, BR-PLC-15, BR-PLC-24: Shop đã duyệt quản lý ảnh quán của mình. Cùng các bước như Staff.</summary>
[ApiController]
[Route("api/shop/place/images")]
[Authorize(Policy = Policies.ShopOnly)]
public sealed class ShopPlaceImagesController(IPlaceImageService images) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<PlaceImageDto>> List(CancellationToken ct) => images.ListAsync(null, ct);

    [HttpPost("uploads")]
    public Task<ImageUploadDto> CreateUpload(CreateImageUploadRequest request, CancellationToken ct) =>
        images.CreateUploadAsync(null, request, ct);

    [HttpPost]
    public Task<IReadOnlyList<PlaceImageDto>> Confirm(ConfirmImageRequest request, CancellationToken ct) =>
        images.ConfirmAsync(null, request, ct);

    [HttpPut("order")]
    public Task<IReadOnlyList<PlaceImageDto>> Reorder(ReorderImagesRequest request, CancellationToken ct) =>
        images.ReorderAsync(null, request, ct);

    [HttpDelete("{imageId:guid}")]
    public Task<IReadOnlyList<PlaceImageDto>> Delete(Guid imageId, CancellationToken ct) => images.DeleteAsync(null, imageId, ct);
}

/// <summary>
/// Kho ảnh giả cho Development (Media:Storage = Fake): nhận PUT như presigned URL của S3 và trả ảnh như CloudFront. Chỉ có ở
/// Development; môi trường khác (hoặc chưa đăng ký FakeMediaStorage) trả 404.
/// </summary>
[ApiController]
[Route("api/dev/media")]
[AllowAnonymous]
public sealed class DevMediaController(IWebHostEnvironment env, IDevMediaStore store) : ControllerBase
{
    public const long MaxBodyBytes = 6 * 1024 * 1024;

    [HttpPut("{**key}")]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Put(string key, [FromQuery] string? token, CancellationToken ct)
    {
        if (Fake() is not { } fake)
        {
            return NotFound();
        }

        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);
        return fake.Put(key, token ?? string.Empty, Request.ContentType, buffer.ToArray()) ? Ok() : StatusCode(403);
    }

    [HttpGet("{**key}")]
    public IActionResult Get(string key)
    {
        if (Fake()?.Get(key) is not { } media)
        {
            return NotFound();
        }

        return File(media.Body, media.ContentType);
    }

    private IDevMediaStore? Fake() => env.IsDevelopment() && store.Available ? store : null;
}
