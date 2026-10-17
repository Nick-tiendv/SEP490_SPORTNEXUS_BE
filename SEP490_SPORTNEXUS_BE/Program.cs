using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;

using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();

// Configure JWT Authentication
var jwtKey = builder.Configuration["Jwt:Key"] ?? "SportNexus_Super_Secret_Key_SEP490_FPTU_2026_Secure_JWT_Key_!@#$%";
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "SportNexusAPI";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "SportNexusClients";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtIssuer,
        ValidAudience = jwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        ClockSkew = TimeSpan.Zero
    };
    options.Events = new JwtBearerEvents
    {
        // SignalR qua WebSocket không gửi được header Authorization từ trình duyệt: lấy token từ ?access_token=
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                context.Token = accessToken;
            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            var dbContext = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
            var userIdStr = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (Guid.TryParse(userIdStr, out var userId))
            {
                var account = await dbContext.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == userId);
                if (account == null || !account.IsActive)
                {
                    context.Fail("Tài khoản của bạn đã bị vô hiệu hóa hoặc không tồn tại.");
                    return;
                }

                if (account.TokenRevokedAt.HasValue)
                {
                    var iatClaim = context.Principal?.FindFirst(JwtRegisteredClaimNames.Iat)?.Value;
                    if (long.TryParse(iatClaim, out var iatSeconds))
                    {
                        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(iatSeconds);
                        if (issuedAt < account.TokenRevokedAt.Value.AddSeconds(-1))
                        {
                            context.Fail("Phiên đăng nhập đã hết hạn hoặc đã bị đăng xuất.");
                            return;
                        }
                    }
                }
            }
        },
        OnChallenge = async context =>
        {
            context.HandleResponse();
            context.Response.StatusCode = 401;
            context.Response.ContentType = "application/json";
            var response = new SEP490_SPORTNEXUS_BE.Services.ResponseModel.ApiResponse<object?>
            {
                StatusCode = 401,
                Message = "Bạn chưa đăng nhập hoặc phiên làm việc đã hết hạn. Vui lòng đăng nhập để tiếp tục.",
                Data = null
            };
            await context.Response.WriteAsJsonAsync(response);
        },
        OnForbidden = async context =>
        {
            context.Response.StatusCode = 403;
            context.Response.ContentType = "application/json";
            var response = new SEP490_SPORTNEXUS_BE.Services.ResponseModel.ApiResponse<object?>
            {
                StatusCode = 403,
                Message = "Bạn không có quyền truy cập vào tài nguyên này.",
                Data = null
            };
            await context.Response.WriteAsJsonAsync(response);
        }
    };
});
builder.Services.AddScoped<IFileStorageService, CloudinaryStorageService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUserProfileService, UserProfileService>();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<IMasterDataRepository, MasterDataRepository>();
builder.Services.AddScoped<IFacilityRepository, FacilityRepository>();
builder.Services.AddScoped<ICourtRepository, CourtRepository>();
builder.Services.AddScoped<ICourtSlotRepository, CourtSlotRepository>();
builder.Services.AddScoped<IMasterDataService, MasterDataService>();
builder.Services.AddScoped<IFacilityService, FacilityService>();
builder.Services.AddScoped<ICourtService, CourtService>();
builder.Services.AddScoped<ICourtSlotService, CourtSlotService>();
builder.Services.AddScoped<IAdminFacilityService, AdminFacilityService>();
builder.Services.AddScoped<IAdminMasterDataService, AdminMasterDataService>();
builder.Services.AddScoped<IOwnerDashboardService, OwnerDashboardService>();
builder.Services.AddScoped<IBookingRepository, BookingRepository>();
builder.Services.AddScoped<IWalletRepository, WalletRepository>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<IWalletService, WalletService>();
builder.Services.AddScoped<ILfgCardRepository, LfgCardRepository>();
builder.Services.AddScoped<ICommunityPostRepository, CommunityPostRepository>();
builder.Services.AddScoped<ILfgService, LfgService>();
builder.Services.AddScoped<IAdminLfgService, AdminLfgService>();
builder.Services.AddScoped<ILfgSettlementService, LfgSettlementService>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.LfgEscrowReleaseWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.NotificationBroadcastWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.BookingReminderWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.BookingSettlementWorker>();
builder.Services.AddScoped<ICommunityService, CommunityService>();
builder.Services.AddScoped<ITournamentRepository, TournamentRepository>();
builder.Services.AddScoped<IBracketMatchRepository, BracketMatchRepository>();
builder.Services.AddScoped<ITournamentService, TournamentService>();
builder.Services.AddScoped<ITournamentCourtService, TournamentCourtService>();
builder.Services.AddScoped<ITeamService, TeamService>();
builder.Services.AddScoped<IAdminTeamService, AdminTeamService>();
builder.Services.AddScoped<ICheckInService, CheckInService>();
builder.Services.AddScoped<IFacilityReviewService, FacilityReviewService>();
builder.Services.AddScoped<IOwnerFacilityReviewService, OwnerFacilityReviewService>();
builder.Services.AddScoped<IAdminFacilityReviewService, AdminFacilityReviewService>();
builder.Services.AddScoped<IAiAssistantService, AiAssistantService>();
builder.Services.AddHttpClient<IPayOsClient, PayOsClient>();
builder.Services.AddHttpClient<IGeminiClient, GeminiClient>(c => c.Timeout = TimeSpan.FromSeconds(40));
builder.Services.AddHttpClient("social", c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IAdminNotificationService, AdminNotificationService>();
builder.Services.AddScoped<IBookingReminderService, BookingReminderService>();
builder.Services.AddScoped<IBookingSettlementService, BookingSettlementService>();
builder.Services.AddScoped<IAdminWalletService, AdminWalletService>();
builder.Services.AddScoped<IWithdrawalService, WithdrawalService>();
builder.Services.AddScoped<IPromotionService, PromotionService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IAdminFairPlayService, AdminFairPlayService>();
builder.Services.AddScoped<IAdminTournamentService, AdminTournamentService>();
builder.Services.AddScoped<IAdminDashboardService, AdminDashboardService>();

// Configure Swagger/OpenAPI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Description = "Chỉ dán token (KHÔNG gõ chữ 'Bearer'), Swagger sẽ tự thêm.",
        Name = "Authorization",
        In = Microsoft.OpenApi.ParameterLocation.Header,
        Type = Microsoft.OpenApi.SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    c.AddSecurityRequirement(document => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", document),
            new List<string>()
        }
    });
});

// Đọc chuỗi kết nối và khai báo dùng PostgreSQL
builder.Services.AddSingleton<SEP490_SPORTNEXUS_BE.Repositories.Interceptors.AuditInterceptor>();
builder.Services.AddDbContext<ApplicationDbContext>((sp, options) => {
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"), x => x.UseNetTopologySuite());
    options.AddInterceptors(sp.GetRequiredService<SEP490_SPORTNEXUS_BE.Repositories.Interceptors.AuditInterceptor>());
});

// (Tùy chọn) Cấu hình CORS để frontend có thể gọi API
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", builder =>
        builder.AllowAnyOrigin()
               .AllowAnyMethod()
               .AllowAnyHeader());

    // SignalR client mặc định gửi kèm credentials nên không dùng được AllowAnyOrigin
    options.AddPolicy("SignalR", builder =>
        builder.SetIsOriginAllowed(_ => true)
               .AllowAnyMethod()
               .AllowAnyHeader()
               .AllowCredentials());
});

// Thông báo realtime
builder.Services.AddSignalR();
builder.Services.AddSingleton<INotificationPusher, SEP490_SPORTNEXUS_BE.API.Hubs.SignalRNotificationPusher>();

var app = builder.Build();

// Cấu hình HTTP request pipeline.
// Luôn bật Swagger (kể cả trên Render) để dễ test đồ án
app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();

// Bật CORS
app.UseCors("AllowAll");

// Khai báo xác thực (Authentication) trước phân quyền (Authorization)
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<SEP490_SPORTNEXUS_BE.API.Hubs.NotificationHub>("/hubs/notifications").RequireCors("SignalR");

app.Run();

