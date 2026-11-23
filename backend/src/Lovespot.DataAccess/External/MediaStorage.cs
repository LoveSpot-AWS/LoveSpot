using System.Collections.Concurrent;
using System.Net;
using Amazon.S3;
using Amazon.S3.Model;

namespace Lovespot.DataAccess.External;

/// <summary>Link tải thẳng lên kho ảnh (presigned PUT): trình duyệt PUT đúng Content-Type này tới Url trước ExpiresAt.</summary>
public sealed record PresignedUpload(string Url, string ContentType, DateTime ExpiresAt);

/// <summary>Thông tin object đã có trong kho ảnh.</summary>
public sealed record MediaObjectInfo(long Size, string? ContentType);

/// <summary>
/// Kho ảnh của Lovespot (BR-PLC-24): S3 riêng tư, người xem đọc qua CloudFront (Media:BaseUrl). Ảnh do trình duyệt tải thẳng lên
/// bằng presigned PUT, API không nhận file. Bản thật: <see cref="S3MediaStorage"/> (Media:Storage = S3, credential từ role của máy
/// qua IMDSv2, không có access key); Development: <see cref="FakeMediaStorage"/> (Media:Storage = Fake).
/// </summary>
public interface IMediaStorage
{
    PresignedUpload CreateUpload(string key, string contentType, TimeSpan lifetime);

    /// <summary>null khi object không tồn tại.</summary>
    Task<MediaObjectInfo?> GetInfoAsync(string key, CancellationToken ct);

    Task DeleteAsync(string key, CancellationToken ct);
}

public sealed class MediaOptions
{
    public const string Section = "Media";

    /// <summary>"S3" hoặc "Fake"; trống là chưa cấu hình (tải ảnh báo lỗi).</summary>
    public string? Storage { get; set; }

    public string? Bucket { get; set; }
    public string? Region { get; set; }

    /// <summary>
    /// Gốc URL hiển thị ảnh, ví dụ https://dxxxx.cloudfront.net (staging, MEDIA_BASE_URL) hoặc /api/dev/media (Development).
    /// place_images.url lưu key tương đối (places/&lt;place_id&gt;/&lt;uuid&gt;.&lt;ext&gt;) và được ghép với giá trị này khi trả về.
    /// </summary>
    public string? BaseUrl { get; set; }
}

/// <summary>Chưa cấu hình Media:Storage: tải ảnh báo lỗi; xem ảnh có sẵn vẫn bình thường.</summary>
public sealed class NotConfiguredMediaStorage : IMediaStorage
{
    private static NotSupportedException Error() => new("Chưa cấu hình kho ảnh (Media:Storage).");

    public PresignedUpload CreateUpload(string key, string contentType, TimeSpan lifetime) => throw Error();
    public Task<MediaObjectInfo?> GetInfoAsync(string key, CancellationToken ct) => throw Error();
    public Task DeleteAsync(string key, CancellationToken ct) => throw Error();
}

/// <summary>Amazon S3. Quyền của role máy chỉ cần s3:PutObject, s3:GetObject, s3:DeleteObject trên places/* của bucket.</summary>
public sealed class S3MediaStorage(IAmazonS3 s3, MediaOptions options) : IMediaStorage
{
    private string Bucket => options.Bucket!;

    /// <summary>
    /// Endpoint theo vùng (https://&lt;bucket&gt;.s3.&lt;region&gt;.amazonaws.com, khớp connect-src của CSP và CORS của bucket). Checksum chỉ
    /// khi bắt buộc: presigned PUT không ký thêm header x-amz-checksum-*, trình duyệt chỉ cần gửi Content-Type.
    /// </summary>
    public static AmazonS3Config ClientConfig(string region) => new()
    {
        RegionEndpoint = Amazon.RegionEndpoint.GetBySystemName(region),
        RequestChecksumCalculation = Amazon.Runtime.RequestChecksumCalculation.WHEN_REQUIRED,
        ResponseChecksumValidation = Amazon.Runtime.ResponseChecksumValidation.WHEN_REQUIRED,
    };

    public PresignedUpload CreateUpload(string key, string contentType, TimeSpan lifetime)
    {
        var expires = DateTime.UtcNow.Add(lifetime);
        // Content-Type nằm trong chữ ký: trình duyệt gửi loại khác thì S3 từ chối.
        var url = s3.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = Bucket,
            Key = key,
            Verb = HttpVerb.PUT,
            ContentType = contentType,
            Expires = expires,
            Protocol = Protocol.HTTPS,
        });
        return new PresignedUpload(url, contentType, expires);
    }

    public async Task<MediaObjectInfo?> GetInfoAsync(string key, CancellationToken ct)
    {
        try
        {
            var head = await s3.GetObjectMetadataAsync(new GetObjectMetadataRequest { BucketName = Bucket, Key = key }, ct);
            return new MediaObjectInfo(head.ContentLength, head.Headers.ContentType);
        }
        catch (AmazonS3Exception e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
        {
            // Không có quyền ListBucket thì S3 trả 403 thay cho 404 với object chưa tồn tại.
            return null;
        }
    }

    public Task DeleteAsync(string key, CancellationToken ct) =>
        s3.DeleteObjectAsync(new DeleteObjectRequest { BucketName = Bucket, Key = key }, ct);
}

/// <summary>
/// Bản giả cho Development và test (Media:Storage = Fake): giữ ảnh trong bộ nhớ. Link tải lên là
/// /api/dev/media/&lt;key&gt;?token=… (DevMediaController, chỉ có ở Development); chỉ nhận PUT với key đã cấp và đúng Content-Type.
/// </summary>
public sealed class FakeMediaStorage : IMediaStorage
{
    public const string UploadPrefix = "/api/dev/media/";

    private readonly ConcurrentDictionary<string, (string Token, string ContentType, DateTime ExpiresAt)> _pending = new();
    private readonly ConcurrentDictionary<string, (byte[] Body, string ContentType)> _objects = new();

    public PresignedUpload CreateUpload(string key, string contentType, TimeSpan lifetime)
    {
        var token = Guid.NewGuid().ToString("N");
        var expires = DateTime.UtcNow.Add(lifetime);
        _pending[key] = (token, contentType, expires);
        return new PresignedUpload($"{UploadPrefix}{key}?token={token}", contentType, expires);
    }

    /// <summary>Nhận PUT như S3 với presigned URL: sai token, hết hạn hoặc sai Content-Type thì từ chối (false).</summary>
    public bool Put(string key, string token, string? contentType, byte[] body)
    {
        if (!_pending.TryGetValue(key, out var p) || p.Token != token || p.ExpiresAt < DateTime.UtcNow
            || !string.Equals(p.ContentType, contentType, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _objects[key] = (body, p.ContentType);
        return true;
    }

    public (byte[] Body, string ContentType)? Get(string key) => _objects.TryGetValue(key, out var o) ? o : null;

    public bool Exists(string key) => _objects.ContainsKey(key);

    public Task<MediaObjectInfo?> GetInfoAsync(string key, CancellationToken ct) =>
        Task.FromResult(_objects.TryGetValue(key, out var o) ? new MediaObjectInfo(o.Body.LongLength, o.ContentType) : null);

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        _objects.TryRemove(key, out _);
        _pending.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
