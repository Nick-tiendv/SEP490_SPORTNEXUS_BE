using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using SEP490_SPORTNEXUS_BE.API;

using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;

var builder = WebApplication.CreateBuilder(args);

// Secret (chuỗi kết nối DB, JWT key...) KHÔNG để trong appsettings.json. Máy dev: appsettings.Local.json (đã gitignore);
// server (Render): biến môi trường ConnectionStrings__DefaultConnection, Jwt__Key. Nạp lại biến môi trường để luôn ưu tiên hơn file local
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true).AddEnvironmentVariables();

if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("DefaultConnection")))
    throw new InvalidOperationException("Thiếu cấu hình ConnectionStrings:DefaultConnection (đặt biến môi trường ConnectionStrings__DefaultConnection hoặc file appsettings.Local.json).");

// Add services to the container.
// Thời gian client gửi lên (body và query) luôn được đổi sang UTC trước khi tới service / DB
builder.Services.AddControllers(options => options.ModelBinderProviders.Insert(0, new UtcDateTimeOffsetModelBinderProvider()))
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new UtcDateTimeOffsetJsonConverter()))
    // Lỗi validation tự động trả cùng dạng ApiResponse { statusCode, message, data, errors }
    .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = ValidationErrorResponse.Create);

// Giới hạn số lần gọi các API đăng nhập / OTP theo IP (chống dò mật khẩu, spam OTP)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsJsonAsync(new SEP490_SPORTNEXUS_BE.Services.ResponseModel.ApiResponse<object?>
        {
            StatusCode = 429,
            Message = "Bạn thao tác quá nhiều lần, vui lòng thử lại sau ít phút.",
            Data = null
        }, token);
    };
    // Đăng nhập, đăng ký, xác thực OTP, đặt lại mật khẩu: 10 lần / phút / IP
    options.AddPolicy(RateLimitPolicies.Auth, ctx => RateLimitPartition.GetFixedWindowLimiter(RateLimitPolicies.ClientIp(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // Gửi OTP / quên mật khẩu (tốn SMS, email): 5 lần / 10 phút / IP
    options.AddPolicy(RateLimitPolicies.Otp, ctx => RateLimitPartition.GetFixedWindowLimiter(RateLimitPolicies.ClientIp(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
    // Tra cứu người dùng theo SĐT: 20 lần / phút / tài khoản (chống dò SĐT ra họ tên)
    options.AddPolicy(RateLimitPolicies.Lookup, ctx => RateLimitPartition.GetFixedWindowLimiter(RateLimitPolicies.UserOrIp(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // Cộng đồng (chống spam), theo tài khoản: đăng bài + tải ảnh 20 lần / 10 phút, bình luận 20 lần / phút, thích / bỏ thích 60 lần / phút
    options.AddPolicy(RateLimitPolicies.CommunityPost, ctx => RateLimitPartition.GetFixedWindowLimiter(RateLimitPolicies.UserOrIp(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
    options.AddPolicy(RateLimitPolicies.CommunityComment, ctx => RateLimitPartition.GetFixedWindowLimiter(RateLimitPolicies.UserOrIp(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy(RateLimitPolicies.CommunityReact, ctx => RateLimitPartition.GetFixedWindowLimiter(RateLimitPolicies.UserOrIp(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// Configure JWT Authentication
var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("Thiếu cấu hình Jwt:Key hoặc key ngắn hơn 32 byte (đặt biến môi trường Jwt__Key hoặc file appsettings.Local.json).");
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
        // Cho lệch 1 phút: đồng hồ điện thoại thường không khớp tuyệt đối với máy chủ
        ClockSkew = TimeSpan.FromMinutes(1)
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
                // Chủ sân bị Admin khóa vẫn giữ phiên để vận hành đơn đã có (xem AccountRules.CanSignIn)
                if (account == null || !SEP490_SPORTNEXUS_BE.Services.Helpers.AccountRules.CanSignIn(account))
                {
                    context.Fail("Tài khoản của bạn đã bị vô hiệu hóa hoặc không tồn tại.");
                    return;
                }

                // Đăng xuất riêng từng máy: phiên (claim sid) phải còn ít nhất một refresh token chưa bị thu hồi
                var sidClaim = context.Principal?.FindFirst(SEP490_SPORTNEXUS_BE.Services.Implementations.AuthService.SessionClaim)?.Value;
                if (Guid.TryParse(sidClaim, out var sessionId)
                    && !await dbContext.RefreshTokens.AsNoTracking().AnyAsync(r => r.AccountId == userId && r.SessionId == sessionId && !r.IsRevoked))
                {
                    context.Fail("Phiên đăng nhập đã hết hạn hoặc đã bị đăng xuất.");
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
// Có Email:BrevoApiKey thì gửi qua Brevo HTTP API (máy chủ chặn cổng SMTP, vd Render gói Free); không có thì gửi SMTP
builder.Services.AddSingleton<SmtpEmailSender>();
builder.Services.AddHttpClient<BrevoEmailSender>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddTransient<IEmailSender>(sp => string.IsNullOrWhiteSpace(sp.GetRequiredService<IConfiguration>()["Email:BrevoApiKey"])
    ? sp.GetRequiredService<SmtpEmailSender>() : sp.GetRequiredService<BrevoEmailSender>());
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
builder.Services.AddScoped<IPricePeriodService, PricePeriodService>();
builder.Services.AddScoped<IAdminFacilityService, AdminFacilityService>();
builder.Services.AddScoped<IAdminMasterDataService, AdminMasterDataService>();
builder.Services.AddScoped<ISportFormatService, SportFormatService>();
builder.Services.AddScoped<IOwnerDashboardService, OwnerDashboardService>();
builder.Services.AddScoped<IDemoRevenueSeedService, DemoRevenueSeedService>();
builder.Services.AddScoped<IDemoTournamentFillService, DemoTournamentFillService>();
builder.Services.AddScoped<IDemoDataSeedService, SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed.DemoDataSeedService>();
builder.Services.AddScoped<IBookingRepository, BookingRepository>();
builder.Services.AddScoped<IWalletRepository, WalletRepository>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<IWalletService, WalletService>();
builder.Services.AddScoped<ILfgCardRepository, LfgCardRepository>();
builder.Services.AddScoped<ICommunityPostRepository, CommunityPostRepository>();
builder.Services.AddScoped<ILfgService, LfgService>();
builder.Services.AddScoped<IAdminLfgService, AdminLfgService>();
builder.Services.AddScoped<ILfgSettlementService, LfgSettlementService>();
builder.Services.AddScoped<IVoucherService, VoucherService>();
builder.Services.AddScoped<ISystemSettingService, SystemSettingService>();
builder.Services.AddScoped<IPolicyDocumentService, PolicyDocumentService>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.LfgEscrowReleaseWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.NotificationBroadcastWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.BookingReminderWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.BookingSettlementWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.DepositExpiryWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.PayoutStatusWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.SlotAutoGenerateWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.FairPlayWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.TournamentWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.ScoreReportWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.AutoRunWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.FacilitySuspensionWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.ShopOrderExpiryWorker>();
builder.Services.AddHostedService<SEP490_SPORTNEXUS_BE.API.BackgroundJobs.SlotHoldExpiryWorker>();
builder.Services.AddScoped<ICommunityService, CommunityService>();
builder.Services.AddScoped<ITournamentRepository, TournamentRepository>();
builder.Services.AddScoped<IBracketMatchRepository, BracketMatchRepository>();
builder.Services.AddScoped<ITournamentService, TournamentService>();
builder.Services.AddScoped<ITournamentCourtService, TournamentCourtService>();
builder.Services.AddScoped<ITeamService, TeamService>();
builder.Services.AddScoped<IRatingService, RatingService>();
builder.Services.AddScoped<ISkillRatingService, SkillRatingService>();
builder.Services.AddScoped<IRecommendationService, RecommendationService>();
builder.Services.AddScoped<IShopService, ShopService>();
builder.Services.AddScoped<IAdminTeamService, AdminTeamService>();
builder.Services.AddScoped<ICheckInService, CheckInService>();
builder.Services.AddScoped<IFairPlayService, FairPlayService>();
builder.Services.AddScoped<IFacilityReviewService, FacilityReviewService>();
builder.Services.AddScoped<IOwnerFacilityReviewService, OwnerFacilityReviewService>();
builder.Services.AddScoped<IAdminFacilityReviewService, AdminFacilityReviewService>();
builder.Services.AddScoped<IAiAssistantService, AiAssistantService>();
builder.Services.AddScoped<IAiKnowledgeService, AiKnowledgeService>();
builder.Services.AddHttpClient<IPayOsClient, PayOsClient>();
builder.Services.AddHttpClient<IPayOsPayoutClient, PayOsPayoutClient>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHttpClient<IGeminiClient, GeminiClient>(c => c.Timeout = TimeSpan.FromSeconds(40));
builder.Services.AddHttpClient("social", c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IAdminNotificationService, AdminNotificationService>();
builder.Services.AddScoped<IBookingReminderService, BookingReminderService>();
builder.Services.AddScoped<IBookingSettlementService, BookingSettlementService>();
builder.Services.AddScoped<IAdminWalletService, AdminWalletService>();
builder.Services.AddScoped<IWalletReconciliationService, WalletReconciliationService>();
builder.Services.AddScoped<IWithdrawalService, WithdrawalService>();
builder.Services.AddScoped<IPromotionService, PromotionService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IAdminFairPlayService, AdminFairPlayService>();
builder.Services.AddScoped<IAdminCommunityService, AdminCommunityService>();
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
// Ca sân đổi (đặt / trả / bảo trì...) → SignalR "courtSlotsChanged" cho người đang xem lịch sân của cơ sở
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<SEP490_SPORTNEXUS_BE.Repositories.Interceptors.ICourtSlotChangeSink, SEP490_SPORTNEXUS_BE.API.Hubs.SignalRCourtSlotNotifier>();
builder.Services.AddSingleton<SEP490_SPORTNEXUS_BE.Repositories.Interceptors.CourtSlotChangeTracker>();
// Bản ghi đổi trạng thái (đơn, chia tiền, LFG, giải, đơn hàng...) → SignalR "statusChanged" cho người đang xem bản ghi đó
builder.Services.AddSingleton<SEP490_SPORTNEXUS_BE.Repositories.Interceptors.IEntityStatusChangeSink, SEP490_SPORTNEXUS_BE.API.Hubs.SignalREntityStatusNotifier>();
builder.Services.AddSingleton<SEP490_SPORTNEXUS_BE.Repositories.Interceptors.EntityStatusChangeTracker>();
builder.Services.AddDbContext<ApplicationDbContext>((sp, options) => {
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"), x => x.UseNetTopologySuite());
    var slotTracker = sp.GetRequiredService<SEP490_SPORTNEXUS_BE.Repositories.Interceptors.CourtSlotChangeTracker>();
    var statusTracker = sp.GetRequiredService<SEP490_SPORTNEXUS_BE.Repositories.Interceptors.EntityStatusChangeTracker>();
    options.AddInterceptors(sp.GetRequiredService<SEP490_SPORTNEXUS_BE.Repositories.Interceptors.AuditInterceptor>(), slotTracker.Save, slotTracker.Transaction, statusTracker.Save, statusTracker.Transaction);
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
// Thông báo tới app: SignalR (đang mở app) + push FCM (app chạy nền / đã tắt, cấu hình Firebase__ServiceAccountJson)
builder.Services.AddSingleton<SEP490_SPORTNEXUS_BE.API.Hubs.SignalRNotificationPusher>();
// Diễn biến giải đang chạy (gọi trận, sân trống, tỉ số trực tiếp) → người đăng nhập đang xem giải và khán giả ở kênh công khai /hubs/live
builder.Services.AddSingleton<ITournamentLiveNotifier, SEP490_SPORTNEXUS_BE.API.Hubs.SignalRTournamentLiveNotifier>();
builder.Services.AddSingleton<INotificationPusher, SEP490_SPORTNEXUS_BE.API.Hubs.PushNotificationPusher>();
builder.Services.AddHttpClient<IFcmClient, FcmClient>(c => c.Timeout = TimeSpan.FromSeconds(15));
// Xác thực SĐT bằng Firebase Phone Auth (Firebase__ProjectId hoặc project_id trong Firebase__ServiceAccountJson)
builder.Services.AddHttpClient<IFirebasePhoneVerifier, FirebasePhoneVerifier>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddScoped<IDeviceTokenService, DeviceTokenService>();

var app = builder.Build();

// Quy tắc thời gian / tiền Admin cấu hình (bảng SystemSettings, xem RuntimeSettings): chưa đặt thì lấy appsettings
// (Lfg:LockMinutes, Tournament:*, Wallet:*, Booking:ReminderLeadMinutes) rồi tới mặc định. Admin lưu thì áp dụng ngay
using (var scope = app.Services.CreateScope())
{
    var stored = new Dictionary<string, string>();
    try
    {
        stored = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SystemSettings.AsNoTracking()
            .ToDictionary(s => s.Key, s => s.Value);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Không đọc được SystemSettings lúc khởi động, dùng cấu hình mặc định");
    }
    SEP490_SPORTNEXUS_BE.Services.Helpers.RuntimeSettings.Load(builder.Configuration, stored);

    // Thể thức thi đấu mẫu cho môn chưa có thể thức (cầu lông, tennis, pickleball, bóng đá, bóng rổ)
    try
    {
        await scope.ServiceProvider.GetRequiredService<ISportFormatService>().EnsureDefaultsAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Không tạo được thể thức thi đấu mẫu lúc khởi động");
    }

    // Nội dung có sẵn của trợ lý AI để Admin sửa tiếp (Admin đã sửa / xóa thì giữ nguyên)
    try
    {
        await scope.ServiceProvider.GetRequiredService<IAiKnowledgeService>().EnsureDefaultsAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Không tạo được nội dung có sẵn của trợ lý AI lúc khởi động");
    }
}

// Cấu hình HTTP request pipeline.
// Luôn bật Swagger (kể cả trên Render) để dễ test đồ án
app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();

// Bật CORS
app.UseCors("AllowAll");

// Khai báo xác thực (Authentication) trước phân quyền (Authorization)
app.UseAuthentication();
// Đặt sau Authentication để các chính sách giới hạn theo tài khoản đọc được người dùng đang đăng nhập
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapHub<SEP490_SPORTNEXUS_BE.API.Hubs.NotificationHub>("/hubs/notifications").RequireCors("SignalR");
app.MapHub<SEP490_SPORTNEXUS_BE.API.Hubs.LiveHub>("/hubs/live").RequireCors("SignalR");

app.Run();

