using System.Net;
using System.Text;
using System.Text.Json;
using Lovespot.Api.BackgroundJobs;
using Lovespot.DataAccess.External;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Lovespot.IntegrationTests.Infrastructure;

/// <summary>Một request API gửi sang AI_service giả: đường dẫn, header khóa, thân JSON.</summary>
public sealed record AiCall(string Path, string? ApiKey, JsonElement Body);

/// <summary>
/// FastAPI giả: ghi lại mọi request và trả lời theo <see cref="Respond"/> (mặc định 500). Dùng chung cho mọi handler HttpClientFactory tạo ra.
/// </summary>
public sealed class FakeAiService
{
    public List<AiCall> Calls { get; } = [];

    /// <summary>Trả lời một request; token bị hủy khi HttpClient hết thời gian (Ai:TimeoutSeconds), như handler mạng thật.</summary>
    public Func<AiCall, CancellationToken, Task<HttpResponseMessage>> Respond { get; set; } =
        (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));

    public static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
    };

    internal sealed class Handler(FakeAiService service) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var text = request.Content is null ? "null" : await request.Content.ReadAsStringAsync(ct);
            var call = new AiCall(
                request.RequestUri!.AbsolutePath,
                request.Headers.TryGetValues(HttpAiClient.ApiKeyHeader, out var v) ? v.Single() : null,
                JsonDocument.Parse(text).RootElement.Clone());
            lock (service.Calls)
            {
                service.Calls.Add(call);
            }

            return await service.Respond(call, ct);
        }
    }
}

/// <summary>
/// API ở Ai:Client = Http trỏ tới AI_service giả (không mở cổng mạng): khóa nội bộ test, timeout 2 giây. Cùng database test với
/// <see cref="ApiFixture"/>; token đăng nhập dev dùng chung khóa ký nên tài khoản tạo bằng ApiFixture gọi được API này.
/// </summary>
public sealed class AiHttpApiFactory : WebApplicationFactory<Program>
{
    public const string ApiKey = "test-internal-key";
    public const int TimeoutSeconds = 2;

    public FakeAiService Ai { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", ApiFixture.ConnectionString);
        builder.UseSetting("Ai:Client", "Http");
        builder.UseSetting("Ai:BaseUrl", "http://ai-service.test/");
        builder.UseSetting("Ai:ApiKey", ApiKey);
        builder.UseSetting("Ai:TimeoutSeconds", TimeoutSeconds.ToString());
        builder.UseSetting("Logging:LogLevel:Default", "Error");
        builder.ConfigureTestServices(services =>
        {
            foreach (var d in services.Where(d => d.ImplementationType == typeof(ScheduledJobsService)).ToList())
            {
                services.Remove(d);
            }

            services.AddHttpClient(HttpAiClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new FakeAiService.Handler(Ai));
        });
    }
}
