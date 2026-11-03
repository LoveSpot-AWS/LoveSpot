using System.Text.Json;
using System.Text.Json.Serialization;
using Lovespot.Api.Auth;
using Lovespot.Api.BackgroundJobs;
using Lovespot.Api.Errors;
using Lovespot.Api.Hubs;
using Lovespot.Business;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Ba lớp: API (lớp này) → Business → Data Access. API chỉ gọi lớp Business;
// AddBusiness tự đăng ký lớp Data Access bên dưới.
builder.Services.AddBusiness(builder.Configuration);

// Người dùng hiện tại, đọc từ JWT. Lớp Business dùng để phân quyền và ghi người thay đổi cho nhật ký.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

// API, lỗi theo ProblemDetails, OpenAPI.
builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(
        new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower)));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

// Xác thực JWT. SignalR gửi token qua query "access_token" khi dùng WebSocket.
builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.Section))
    .Validate(o => o.SigningKey.Length >= 32, "Jwt:SigningKey phải dài ít nhất 32 ký tự.")
    .ValidateOnStart();
builder.Services.AddSingleton<TokenService>();

var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Thiếu cấu hình Jwt.");
if (string.IsNullOrEmpty(jwt.SigningKey) || jwt.SigningKey.Length < 32)
{
    throw new InvalidOperationException("Jwt:SigningKey phải dài ít nhất 32 ký tự (đặt qua biến môi trường Jwt__SigningKey).");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = jwt.CreateKey(),
            NameClaimType = JwtClaims.Subject,
            RoleClaimType = JwtClaims.Role,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = token;
                }

                return Task.CompletedTask;
            },
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.StaffOrAdmin, p => p.RequireClaim(JwtClaims.Role, Roles.Staff, Roles.Admin))
    .AddPolicy(Policies.AdminOnly, p => p.RequireClaim(JwtClaims.Role, Roles.Admin))
    .AddPolicy(Policies.ShopOnly, p => p.RequireClaim(JwtClaims.Role, Roles.Shop));

// Thời gian thực.
builder.Services.AddSignalR();
builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();

// Việc định kỳ.
builder.Services.AddHostedService<ScheduledJobsService>();

// CORS cho web người dùng và web quản trị.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<ChatHub>("/hubs/chat");
app.MapHealthChecks("/health");

app.Run();

public partial class Program
{
}
