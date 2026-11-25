using System.Text.Json;
using System.Text.Json.Serialization;
using Lovespot.Api.Auth;
using Lovespot.Api.BackgroundJobs;
using Lovespot.Api.Errors;
using Lovespot.Api.Hubs;
using Lovespot.Business;
using Microsoft.AspNetCore.SignalR;

var builder = WebApplication.CreateBuilder(args);

// Ba lớp: API (lớp này) → Business → Data Access. API chỉ gọi lớp Business;
// AddBusiness tự đăng ký lớp Data Access bên dưới.
builder.Services.AddBusiness(builder.Configuration);

// API, lỗi theo ProblemDetails, OpenAPI.
builder.Services
    .AddControllers(o => o.Filters.Add<DispatchNotificationsFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(
        new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower)));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();
builder.Services.AddLovespotOpenApi();
builder.Services.AddHealthChecks();

// Xác thực (Dev hoặc Cognito) và phân quyền theo vai trò, trạng thái đọc từ bảng users. Xem Auth/AuthSetup.cs.
builder.AddLovespotAuth();

// Thời gian thực.
builder.Services.AddSignalR();
builder.Services.AddSingleton<IUserIdProvider, AccountUserIdProvider>();
builder.Services.AddSingleton<Lovespot.Business.Notifications.IRealtimePusher, SignalRRealtimePusher>();

// Việc định kỳ.
builder.Services.AddHostedService<ScheduledJobsService>();

// CORS cho web người dùng và web quản trị: Cors:AllowedOrigins gộp với Cors:PublicOrigins (PUBLIC_ORIGINS), xem Auth/CorsOrigins.cs.
var allowedOrigins = CorsOrigins.Read(builder.Configuration);
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

// Chế độ Demo (chỉ Staging) và các bản giả: chỉ Development, hoặc Staging đang bật Demo. Sai thì từ chối khởi động.
if (DemoMode.Validate(builder.Environment.EnvironmentName, DemoMode.Enabled(builder.Configuration), DemoMode.AccessCode(builder.Configuration)) is { } demoError)
{
    throw new InvalidOperationException(demoError);
}

var fakesAllowed = DemoMode.FakesAllowed(builder.Environment, builder.Configuration);
foreach (var (key, fake) in new[] { ("Ai:Client", "Fake"), ("Payments:Gateway", "Fake"), ("Identity:Admin", "Fake"), ("Media:Storage", "Fake") })
{
    if (string.Equals(builder.Configuration[key], fake, StringComparison.OrdinalIgnoreCase) && !fakesAllowed)
    {
        throw new InvalidOperationException($"{key} = {fake} chỉ dùng ở Development hoặc Staging bật chế độ Demo.");
    }
}

// Đăng nhập bằng Cognito thì tài khoản Staff do Admin tạo cũng phải ở Cognito, nếu không Staff không đăng nhập được.
if (!builder.Environment.IsDevelopment()
    && string.Equals(builder.Configuration["Auth:Mode"], "Cognito", StringComparison.OrdinalIgnoreCase)
    && !string.Equals(builder.Configuration["Identity:Admin"], "Cognito", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("Auth:Mode = Cognito cần Identity:Admin = Cognito.");
}

// AI_service chỉ nhận request có khóa nội bộ: ngoài Development phải có Ai:ApiKey (Secrets Manager hoặc .env.staging).
if (!builder.Environment.IsDevelopment()
    && string.Equals(builder.Configuration["Ai:Client"], "Http", StringComparison.OrdinalIgnoreCase)
    && string.IsNullOrWhiteSpace(builder.Configuration["Ai:ApiKey"]))
{
    throw new InvalidOperationException("Ai:Client = Http cần Ai:ApiKey (khóa nội bộ của AI_service).");
}

var app = builder.Build();

// IP thật của người gọi (BR-AI-19): chỉ tin X-Forwarded-For từ proxy đã khai báo. Xem Auth/ClientNetwork.cs.
var forwarded = ClientNetwork.BuildOptions(app.Configuration);
if (!app.Environment.IsDevelopment() && app.Configuration.GetSection(ClientNetwork.KnownProxiesKey).Get<string[]>() is not { Length: > 0 })
{
    app.Logger.LogWarning("Chưa khai báo {Key}: sau proxy thì mọi Guest dùng chung IP của proxy.", ClientNetwork.KnownProxiesKey);
}

app.UseForwardedHeaders(forwarded);
app.UseExceptionHandler();
app.UseStatusCodePages();

// Trang thử API: http://localhost:5080/scalar (chỉ Development).
if (app.Environment.IsDevelopment())
{
    app.MapLovespotApiReference();
}

app.UseCors();
app.UseAuthentication();
app.UseAccountContext();
app.UseAuthorization();

app.MapControllers();
app.MapHub<ChatHub>("/hubs/chat");
app.MapHealthChecks("/health");

app.Run();

public partial class Program
{
}
