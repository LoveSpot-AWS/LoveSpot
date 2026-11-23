using System.Text;
using Lovespot.Business;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.Business.Places;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// Script dòng lệnh cho đội vận hành. Lệnh:
//   import-places <file.csv> [--dry-run] [--map scraped]
//     Nạp địa điểm theo docs/places-import-format.md (BR-PLC-17, BR-PLC-18). Id địa điểm = UUID v5 của external_id (PlaceIds).
//     --map scraped: file seed của AI_service; đổi danh mục, chỉ giữ tag món ăn tiếng Việt (ScrapedPlaceMapping).
//     BR-PLC-23: chỉ nạp nguồn trong Places:AllowedDataProviders của môi trường (appsettings.{DOTNET_ENVIRONMENT}.json:
//     Development, Staging cho osm, prod_r, pilot_p; Production chỉ osm; thiếu cấu hình thì từ chối mọi dòng).
//   sanitize-reviews <vào.csv> <ra.csv>
//     Làm sạch reviews.csv trước khi đóng gói dữ liệu (ReviewSanitizer): bỏ cột author, che số điện thoại, email, URL trong
//     review_text. Không cần cơ sở dữ liệu. scripts/pack-data.* gọi lệnh này.
//   exclude-venues <danh-sách.json> <vào.csv> <ra.csv>
//     Loại quán theo danh sách (data/exclude-venues.json: dòng rác khi cào) khỏi một file CSV của bộ dữ liệu, kể cả mọi review
//     của quán đó (VenueExclusion). Không cần cơ sở dữ liệu. scripts/pack-data.* gọi lệnh này trước khi làm sạch.
// Chuỗi kết nối: ConnectionStrings__Default, hoặc appsettings.{DOTNET_ENVIRONMENT}.json.
// Mã thoát: 0 chạy xong, 1 sai tham số hoặc file, 2 lỗi cơ sở dữ liệu, 3 làm sạch xong mà vẫn còn mẫu chưa che.

Console.OutputEncoding = Encoding.UTF8;
if (args.Length > 0 && args[0] == "sanitize-reviews")
{
    return Lovespot.Tools.SanitizeReviewsCommand.Run(args);
}

if (args.Length > 0 && args[0] == "exclude-venues")
{
    return Lovespot.Tools.ExcludeVenuesCommand.Run(args);
}

const string Usage =
    "Cách dùng: Lovespot.Tools import-places <file.csv> [--dry-run] [--map scraped]\n"
    + "           Lovespot.Tools sanitize-reviews <vào.csv> <ra.csv>\n"
    + "           Lovespot.Tools exclude-venues <danh-sách.json> <vào.csv> <ra.csv>";
if (args.Length < 2 || args[0] != "import-places")
{
    Console.Error.WriteLine(Usage);
    return 1;
}

var path = args[1];
var dryRun = false;
var scraped = false;
for (var i = 2; i < args.Length; i++)
{
    if (args[i] == "--dry-run")
    {
        dryRun = true;
    }
    else if (args[i] == "--map" && i + 1 < args.Length && args[i + 1] == ScrapedPlaceMapping.Name)
    {
        scraped = true;
        i++;
    }
    else
    {
        Console.Error.WriteLine(Usage);
        return 1;
    }
}
if (!File.Exists(path))
{
    Console.Error.WriteLine($"Không tìm thấy file: {path}");
    return 1;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    ContentRootPath = AppContext.BaseDirectory,
    Args = [],
});
builder.Services.AddBusiness(builder.Configuration);
builder.Services.AddSingleton<ICurrentUser, NoCurrentUser>();
builder.Services.AddSingleton<IRealtimePusher, NoRealtimePusher>();
builder.Services.AddSingleton<IExternalIdentityProvider, NoExternalIdentity>();
builder.Services.AddSingleton<IRequestClient, NoRequestClient>();
using var host = builder.Build();

using var scope = host.Services.CreateScope();
var importer = scope.ServiceProvider.GetRequiredService<IPlaceImportService>();
PlaceImportReport report;
try
{
    report = await importer.ImportAsync(await File.ReadAllTextAsync(path, Encoding.UTF8), dryRun, CancellationToken.None, scraped);
}
catch (FormatException ex)
{
    Console.Error.WriteLine("File không hợp lệ: " + ex.Message);
    return 1;
}
catch (Exception ex) when (ex is not OutOfMemoryException)
{
    Console.Error.WriteLine("Lỗi khi ghi cơ sở dữ liệu, không có thay đổi nào được ghi: " + ex.GetBaseException().Message);
    return 2;
}

Console.WriteLine(dryRun ? "== CHẠY THỬ (không ghi gì) ==" : "== ĐÃ NẠP ==");
Console.WriteLine($"Dòng dữ liệu: {report.TotalRows} (hợp lệ {report.ValidRows}, lỗi {report.Errors.Count})");
Console.WriteLine($"Địa điểm tạo mới: {report.PlacesCreated}; đã có, bỏ qua: {report.SkippedExisting}; ảnh: {report.ImagesCreated}");
Console.WriteLine($"Danh mục tạo mới: {report.CategoriesCreated.Count}{List(report.CategoriesCreated)}");
Console.WriteLine($"Tag tạo mới: {report.TagsCreated.Count}{List(report.TagsCreated)}");
if (report.DroppedTags is { } dropped)
{
    Console.WriteLine($"Tag nguồn không nhập (slug tiếng Anh, tag suy từ review, không phải món ăn): {dropped.Count} loại, "
        + $"{dropped.Values.Sum()} lần gặp. Nhiều nhất: "
        + string.Join(", ", dropped.OrderByDescending(x => x.Value).Take(10).Select(x => $"{x.Key} ({x.Value})")));
}
foreach (var error in report.Errors)
{
    Console.WriteLine($"  Dòng {error.Line}{(error.ExternalId is null ? "" : $" ({error.ExternalId})")}: {string.Join(" ", error.Errors)}");
}

return 0;

static string List(IReadOnlyList<string> names) => names.Count == 0 ? "" : " – " + string.Join(", ", names);

/// <summary>Script không có người dùng đăng nhập; người thực hiện trong nhật ký do service đặt (import).</summary>
internal sealed class NoCurrentUser : ICurrentUser
{
    public Guid? UserId => null;
    public string? Role => null;
    public string? Status => null;
}

/// <summary>Không có danh tính đăng nhập.</summary>
internal sealed class NoExternalIdentity : IExternalIdentityProvider
{
    public Task<ExternalIdentity?> GetAsync(CancellationToken ct) => Task.FromResult<ExternalIdentity?>(null);
}

/// <summary>
/// Script không có request HTTP nên không có IP người gọi. Thiếu bản này thì host ở Development (kiểm service khi build) không
/// khởi động được, vì AiPlans cần IRequestClient (BR-AI-19, thêm 12/11/2026).
/// </summary>
internal sealed class NoRequestClient : IRequestClient
{
    public System.Net.IPAddress? IpAddress => null;
}

/// <summary>Nạp dữ liệu không gửi thông báo thời gian thực.</summary>
internal sealed class NoRealtimePusher : IRealtimePusher
{
    public Task PushAsync(Guid userId, string eventName, object payload, CancellationToken ct) => Task.CompletedTask;
}
