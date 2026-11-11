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

// CORS cho web người dùng và web quản trị.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

// Dịch vụ AI giả lập chỉ dùng ở Development.
if (string.Equals(builder.Configuration["Ai:Client"], "Fake", StringComparison.OrdinalIgnoreCase)
    && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("Ai:Client = Fake chỉ dùng ở môi trường Development.");
}

// Cổng thanh toán giả lập chỉ dùng ở Development.
if (string.Equals(builder.Configuration["Payments:Gateway"], "Fake", StringComparison.OrdinalIgnoreCase)
    && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("Payments:Gateway = Fake chỉ dùng ở môi trường Development.");
}

// Quản trị tài khoản đăng nhập giả lập chỉ dùng ở Development.
if (string.Equals(builder.Configuration["Identity:Admin"], "Fake", StringComparison.OrdinalIgnoreCase)
    && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("Identity:Admin = Fake chỉ dùng ở môi trường Development.");
}

var app = builder.Build();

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
