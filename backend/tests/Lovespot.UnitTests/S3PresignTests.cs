using Amazon.Runtime;
using Amazon.S3;
using Lovespot.DataAccess.External;

namespace Lovespot.UnitTests;

/// <summary>
/// Presigned PUT của kho ảnh (BR-PLC-24) ký bằng SDK thật, không gọi mạng (credential giả). Trình duyệt PUT thẳng lên S3 nên URL
/// phải trỏ endpoint theo vùng (khớp CSP connect-src, CORS của bucket) và chỉ ký host, content-type (không đòi header checksum).
/// </summary>
public class S3PresignTests
{
    private static readonly MediaOptions Options = new() { Storage = "S3", Bucket = "lovespot-staging-media-762948750428", Region = "ap-southeast-1" };

    private static Uri Presign(string key, string contentType)
    {
        using var client = new AmazonS3Client(new BasicAWSCredentials("TESTACCESSKEYID", "test-secret-not-real"), S3MediaStorage.ClientConfig("ap-southeast-1"));
        var upload = new S3MediaStorage(client, Options).CreateUpload(key, contentType, TimeSpan.FromMinutes(10));
        Assert.Equal(contentType, upload.ContentType);
        return new Uri(upload.Url);
    }

    [Fact]
    public void Presigned_put_uses_regional_virtual_host_and_signs_only_host_and_content_type()
    {
        var uri = Presign("places/0f8fad5b-d9cb-469f-a165-70867728950e/0123456789abcdef0123456789abcdef.webp", "image/webp");
        Assert.Equal("https", uri.Scheme);
        Assert.Equal("lovespot-staging-media-762948750428.s3.ap-southeast-1.amazonaws.com", uri.Host);
        Assert.Equal("/places/0f8fad5b-d9cb-469f-a165-70867728950e/0123456789abcdef0123456789abcdef.webp", uri.AbsolutePath);

        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        Assert.Equal("AWS4-HMAC-SHA256", query["X-Amz-Algorithm"]);
        Assert.Equal("600", query["X-Amz-Expires"]);
        Assert.Equal(["content-type", "host"], query["X-Amz-SignedHeaders"]!.Split(';').Order());
        Assert.DoesNotContain(query.AllKeys, k => k!.StartsWith("x-amz-checksum", StringComparison.OrdinalIgnoreCase)
            || k.StartsWith("x-amz-sdk-checksum", StringComparison.OrdinalIgnoreCase));
    }
}
