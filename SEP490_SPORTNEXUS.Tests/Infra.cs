using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using Npgsql;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Interceptors;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.Implementations;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using Xunit;

[assembly: CollectionBehavior(MaxParallelThreads = 6)]

namespace SportNexus.ServiceTests;

/// <summary>
/// Mô tả một test case để sinh file Unit Test theo template FPT.
/// Mỗi phương thức test = một UTCID. pre / input: nhiều mục ngăn bằng '|'.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class UTAttribute(string function, char type, string pre = "", string input = "", string ret = "", string msg = "", string exc = "") : Attribute
{
    public string Function { get; } = function;
    public char Type { get; } = type;
    public string Pre { get; } = pre;
    public string Input { get; } = input;
    public string Ret { get; } = ret;
    public string Msg { get; } = msg;
    public string Exc { get; } = exc;
}

/// <summary>Mỗi lớp test có một database riêng, sao chép từ ut_template (đã chạy đủ migration).</summary>
public sealed class DbFixture : IDisposable
{
    /// <summary>Máy chủ PostgreSQL riêng để test (không dùng DB dùng chung); đổi bằng biến môi trường UT_PG</summary>
    public static readonly string Server = Environment.GetEnvironmentVariable("UT_PG") ?? "Host=localhost;Port=5440;Username=postgres";
    /// <summary>DB mẫu đã chạy đủ migration, mỗi lớp test sao chép từ đây; đổi bằng biến môi trường UT_TEMPLATE</summary>
    public static readonly string Template = Environment.GetEnvironmentVariable("UT_TEMPLATE") ?? "ut_template";
    public string Name { get; } = "ut_" + Guid.NewGuid().ToString("N")[..12];
    public string Conn => $"{Server};Database={Name};Pooling=true;Maximum Pool Size=20";
    public Fakes Fakes { get; } = new();
    public ServiceProvider Provider { get; }

    public DbFixture()
    {
        Exec($"CREATE DATABASE \"{Name}\" TEMPLATE {Template}");
        Provider = TestHost.Build(Conn, Fakes);
    }

    static void Exec(string sql)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                using var c = new NpgsqlConnection($"{Server};Database=postgres;Pooling=false");
                c.Open();
                using var cmd = new NpgsqlCommand(sql, c);
                cmd.ExecuteNonQuery();
                return;
            }
            // nhiều lớp cùng sao chép template một lúc: chờ rồi thử lại
            catch (PostgresException ex) when (ex.SqlState == "55006" && i < 30) { Thread.Sleep(300); }
        }
    }

    public void Dispose()
    {
        Provider.Dispose();
        NpgsqlConnection.ClearAllPools();
        try { Exec($"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)"); } catch { }
    }
}

public static class TestHost
{
    public static readonly Dictionary<string, string?> Config = new()
    {
        ["Jwt:Key"] = "sportnexus-unit-test-signing-key-0123456789-abcdef",
        ["Jwt:Issuer"] = "SportNexus",
        ["Jwt:Audience"] = "SportNexusClient",
        ["Jwt:AccessTokenMinutes"] = "60",
        ["Jwt:RefreshTokenDays"] = "30",
        ["Qr:SigningKey"] = "sportnexus-unit-test-qr-key",
        ["PayOS:ClientId"] = "ut-client",
        ["PayOS:ApiKey"] = "ut-api",
        ["PayOS:ChecksumKey"] = "ut-checksum",
        ["PayOS:ReturnUrl"] = "http://localhost:5173/wallet/return",
        ["PayOS:CancelUrl"] = "http://localhost:5173/wallet/cancel",
        ["Gemini:ApiKey"] = "ut-gemini",
        ["Auth:Google:ClientId"] = "ut-google-client",
        ["Auth:Facebook:AppId"] = "ut-fb-app",
        ["Auth:Facebook:AppSecret"] = "ut-fb-secret",
        ["Wallet:AllowAdminCredit"] = "true",
    };

    public static ServiceProvider Build(string conn, Fakes fakes)
    {
        var s = new ServiceCollection();
        s.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(Config).Build());
        s.AddLogging(b => b.Services.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(new ErrorFileLogger()));
        s.AddSingleton<IHttpClientFactory>(fakes.Http);
        s.AddSingleton<AuditInterceptor>();
        s.AddSingleton<IEntityStatusChangeSink>(fakes.Status);
        s.AddSingleton<ITournamentLiveNotifier>(fakes.Live);
        s.AddSingleton<EntityStatusChangeTracker>();
        s.AddDbContext<ApplicationDbContext>((sp, o) =>
        {
            o.UseNpgsql(conn, x => x.UseNetTopologySuite());
            var st = sp.GetRequiredService<EntityStatusChangeTracker>();
            o.AddInterceptors(sp.GetRequiredService<AuditInterceptor>(), st.Save, st.Transaction);
        });
        // dịch vụ ngoài: bản giả
        s.AddSingleton<IFileStorageService>(fakes.Storage);
        s.AddSingleton<IEmailSender>(fakes.Email);
        s.AddSingleton<IPayOsClient>(fakes.PayOs);
        s.AddSingleton<IPayOsPayoutClient>(fakes.Payout);
        s.AddSingleton<IGeminiClient>(fakes.Gemini);
        s.AddSingleton<INotificationPusher>(fakes.Pusher);
        s.AddSingleton<IFcmClient>(fakes.Fcm);
        s.AddSingleton<IFirebasePhoneVerifier>(fakes.Phone);
        // đăng ký giống Program.cs
        s.AddScoped<IAuthService, AuthService>();
        s.AddScoped<IUserProfileService, UserProfileService>();
        s.AddScoped<IAccountService, AccountService>();
        s.AddScoped<IMasterDataRepository, MasterDataRepository>();
        s.AddScoped<IFacilityRepository, FacilityRepository>();
        s.AddScoped<ICourtRepository, CourtRepository>();
        s.AddScoped<ICourtSlotRepository, CourtSlotRepository>();
        s.AddScoped<IMasterDataService, MasterDataService>();
        s.AddScoped<IFacilityService, FacilityService>();
        s.AddScoped<ICourtService, CourtService>();
        s.AddScoped<ICourtSlotService, CourtSlotService>();
        s.AddScoped<IPricePeriodService, PricePeriodService>();
        s.AddScoped<IAdminFacilityService, AdminFacilityService>();
        s.AddScoped<IAdminMasterDataService, AdminMasterDataService>();
        s.AddScoped<ISportFormatService, SportFormatService>();
        s.AddScoped<IOwnerDashboardService, OwnerDashboardService>();
        s.AddScoped<IDemoRevenueSeedService, DemoRevenueSeedService>();
        s.AddScoped<IDemoDataSeedService, SEP490_SPORTNEXUS_BE.Services.Implementations.DemoSeed.DemoDataSeedService>();
        s.AddScoped<IDemoTournamentFillService, DemoTournamentFillService>();
        s.AddScoped<IBookingRepository, BookingRepository>();
        s.AddScoped<IWalletRepository, WalletRepository>();
        s.AddScoped<IBookingService, BookingService>();
        s.AddScoped<IVoucherService, VoucherService>();
        s.AddScoped<ISystemSettingService, SystemSettingService>();
        s.AddScoped<IPolicyDocumentService, PolicyDocumentService>();
        s.AddScoped<IWalletService, WalletService>();
        s.AddScoped<ILfgCardRepository, LfgCardRepository>();
        s.AddScoped<ICommunityPostRepository, CommunityPostRepository>();
        s.AddScoped<ILfgService, LfgService>();
        s.AddScoped<IAdminLfgService, AdminLfgService>();
        s.AddScoped<ILfgSettlementService, LfgSettlementService>();
        s.AddScoped<ICommunityService, CommunityService>();
        s.AddScoped<ITournamentRepository, TournamentRepository>();
        s.AddScoped<IBracketMatchRepository, BracketMatchRepository>();
        s.AddScoped<ITournamentService, TournamentService>();
        s.AddScoped<ITournamentCourtService, TournamentCourtService>();
        s.AddScoped<ITeamService, TeamService>();
        s.AddScoped<IRatingService, RatingService>();
        s.AddScoped<ISkillRatingService, SkillRatingService>();
        s.AddScoped<IRecommendationService, RecommendationService>();
        s.AddScoped<IShopService, ShopService>();
        s.AddScoped<IAdminTeamService, AdminTeamService>();
        s.AddScoped<ICheckInService, CheckInService>();
        s.AddScoped<IFairPlayService, FairPlayService>();
        s.AddScoped<IFacilityReviewService, FacilityReviewService>();
        s.AddScoped<IOwnerFacilityReviewService, OwnerFacilityReviewService>();
        s.AddScoped<IAdminFacilityReviewService, AdminFacilityReviewService>();
        s.AddScoped<IAiAssistantService, AiAssistantService>();
        s.AddScoped<IAiKnowledgeService, AiKnowledgeService>();
        s.AddScoped<IPaymentService, PaymentService>();
        s.AddScoped<INotificationService, NotificationService>();
        s.AddScoped<IAdminNotificationService, AdminNotificationService>();
        s.AddScoped<IBookingReminderService, BookingReminderService>();
        s.AddScoped<IBookingSettlementService, BookingSettlementService>();
        s.AddScoped<IAdminWalletService, AdminWalletService>();
        s.AddScoped<IWalletReconciliationService, WalletReconciliationService>();
        s.AddScoped<IWithdrawalService, WithdrawalService>();
        s.AddScoped<IPromotionService, PromotionService>();
        s.AddScoped<IReportService, ReportService>();
        s.AddScoped<IAdminFairPlayService, AdminFairPlayService>();
        s.AddScoped<IAdminCommunityService, AdminCommunityService>();
        s.AddScoped<IAdminTournamentService, AdminTournamentService>();
        s.AddScoped<IAdminDashboardService, AdminDashboardService>();
        s.AddScoped<IDeviceTokenService, DeviceTokenService>();
        return s.BuildServiceProvider();
    }
}

/// <summary>Ghi log mức Error (kèm exception) của service ra file để tra nguyên nhân khi service trả 500.</summary>
public sealed class ErrorFileLogger : Microsoft.Extensions.Logging.ILoggerProvider, Microsoft.Extensions.Logging.ILogger
{
    static readonly string Path = System.IO.Path.Combine(AppContext.BaseDirectory, "service-errors.log");
    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => this;
    public void Dispose() { }
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => logLevel >= Microsoft.Extensions.Logging.LogLevel.Error;
    public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel)) return;
        lock (Path) File.AppendAllText(Path, $"[{DateTime.Now:HH:mm:ss}] {formatter(state, exception)}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
    }
}

// ------------------------------------------------------------------ bản giả của dịch vụ ngoài
public sealed class Fakes
{
    public FakeStorage Storage { get; } = new();
    public FakeEmail Email { get; } = new();
    public FakePayOs PayOs { get; } = new();
    public FakePayOsPayout Payout { get; } = new();
    public FakeGemini Gemini { get; } = new();
    public FakePusher Pusher { get; } = new();
    public FakeFcm Fcm { get; } = new();
    public FakePhone Phone { get; } = new();
    public FakeHttpFactory Http { get; } = new();
    public FakeStatusSink Status { get; } = new();
    public FakeLive Live { get; } = new();
}

/// <summary>Ghi lại các sự kiện realtime của giải đã phát</summary>
public sealed class FakeLive : ITournamentLiveNotifier
{
    public readonly System.Collections.Concurrent.ConcurrentQueue<(Guid Tournament, string Event, object Payload)> Events = new();
    public void Publish(Guid tournamentId, string eventName, object payload) => Events.Enqueue((tournamentId, eventName, payload));
}

/// <summary>Ghi lại các "statusChanged" đã báo</summary>
public sealed class FakeStatusSink : IEntityStatusChangeSink
{
    public readonly System.Collections.Concurrent.ConcurrentQueue<EntityStatusChange> Changes = new();
    public void Publish(IReadOnlyCollection<EntityStatusChange> changes) { foreach (var c in changes) Changes.Enqueue(c); }
}

public sealed class FakeStorage : IFileStorageService
{
    public bool Fail { get; set; }
    public int Uploads;
    public Task<string> UploadImageAsync(Stream stream, string fileName, string folder, string? publicId = null, bool squareCrop = true)
    {
        if (Fail) throw new InvalidOperationException("Cloudinary unavailable");
        Interlocked.Increment(ref Uploads);
        return Task.FromResult($"https://res.cloudinary.com/ut/{folder}/{Guid.NewGuid():N}.jpg");
    }
    public Task<string> UploadPrivateImageAsync(Stream stream, string fileName, string folder)
    {
        if (Fail) throw new InvalidOperationException("Cloudinary unavailable");
        Interlocked.Increment(ref Uploads);
        return Task.FromResult($"auth:{folder}/{Guid.NewGuid():N}.jpg");
    }
    public Task<string> UploadDocumentAsync(Stream stream, string fileName, string folder)
    {
        if (Fail) throw new InvalidOperationException("Cloudinary unavailable");
        Interlocked.Increment(ref Uploads);
        return Task.FromResult($"https://res.cloudinary.com/ut/raw/upload/{folder}/{Guid.NewGuid():N}.pdf");
    }
    public string ResolveUrl(string stored) => stored.StartsWith("auth:") ? $"https://res.cloudinary.com/ut/image/authenticated/s--sig--/{stored[5..]}" : stored;
}

public sealed class FakeEmail : IEmailSender
{
    public bool IsConfigured { get; set; } = true;
    public List<(string To, string Subject, string Body, IReadOnlyList<EmailInlineImage>? Images)> Sent { get; } = new();
    public Task SendAsync(string toAddress, string subject, string htmlBody, IReadOnlyList<EmailInlineImage>? inlineImages = null)
    { lock (Sent) Sent.Add((toAddress, subject, htmlBody, inlineImages)); return Task.CompletedTask; }
}

public sealed class FakePayOs : IPayOsClient
{
    public bool IsConfigured { get; set; } = true;
    public bool Fail { get; set; }
    public bool ValidSignature { get; set; } = true;
    public Task<PayOsPaymentLink> CreatePaymentLinkAsync(long orderCode, int amount, string description, DateTimeOffset expiredAt, string? returnUrl = null, string? cancelUrl = null)
    {
        if (Fail) throw new HttpRequestException("PayOS unavailable");
        return Task.FromResult(new PayOsPaymentLink($"https://pay.payos.vn/web/{orderCode}", "000201010212", $"plink-{orderCode}"));
    }
    public Task<bool> CancelPaymentLinkAsync(long orderCode, string reason) => Task.FromResult(true);
    public bool VerifyWebhook(JsonElement data, string? signature) => ValidSignature;
    public string Sign(string data) => "ut-signature";
}

/// <summary>PayOS chi hộ giả: lệnh chi lưu theo referenceId (= Id yêu cầu rút "N"); test đặt kết quả / lỗi theo từng yêu cầu</summary>
public sealed class FakePayOsPayout : IPayOsPayoutClient
{
    public bool IsConfigured { get; set; } = true;
    /// <summary>Lệnh chi PayOS đang có, theo referenceId</summary>
    public System.Collections.Concurrent.ConcurrentDictionary<string, PayOsPayoutResult> Payouts { get; } = new();
    /// <summary>Trạng thái trả về ngay khi tạo lệnh (mặc định PROCESSING)</summary>
    public System.Collections.Concurrent.ConcurrentDictionary<string, PayOsPayoutState> OnCreate { get; } = new();
    /// <summary>Lỗi ném ra khi tạo lệnh</summary>
    public System.Collections.Concurrent.ConcurrentDictionary<string, Exception> CreateErrors { get; } = new();
    public static string Ref(Guid withdrawalId) => withdrawalId.ToString("N");

    public Task<PayOsPayoutResult> CreatePayoutAsync(string referenceId, int amount, string description, string toBin, string toAccountNumber)
    {
        if (CreateErrors.TryGetValue(referenceId, out var ex)) throw ex;
        var state = OnCreate.GetValueOrDefault(referenceId, PayOsPayoutState.Processing);
        var r = Payouts.GetOrAdd(referenceId, id => new PayOsPayoutResult("po-" + id, state, state == PayOsPayoutState.Succeeded ? "FT-" + id[..6] : null, null));
        return Task.FromResult(r);
    }
    public Task<PayOsPayoutResult?> GetByReferenceAsync(string referenceId) => Task.FromResult(Payouts.TryGetValue(referenceId, out var r) ? r : null);

    /// <summary>Giả lập PayOS đổi trạng thái lệnh chi</summary>
    public void Set(Guid withdrawalId, PayOsPayoutState state, string? bankRef = null, string? error = null) =>
        Payouts[Ref(withdrawalId)] = new PayOsPayoutResult("po-" + Ref(withdrawalId), state, bankRef, error);
}

public sealed class FakeGemini : IGeminiClient
{
    public bool IsConfigured { get; set; } = true;
    public Func<string>? Reply { get; set; }
    public Exception? Error { get; set; }
    /// <summary>Chạy trước khi trả lời (vd chờ để giả lập Gemini trả lời chậm)</summary>
    public Func<Task>? BeforeReply { get; set; }
    /// <summary>Prompt và lịch sử của lần gọi gần nhất</summary>
    public string? LastSystemInstruction { get; private set; }
    public List<(string Role, string Text)> LastHistory { get; private set; } = new();
    public async Task<string> GenerateJsonAsync(string systemInstruction, IEnumerable<(string Role, string Text)> history, object responseSchema)
    {
        LastSystemInstruction = systemInstruction;
        LastHistory = history.ToList();
        if (BeforeReply != null) await BeforeReply();
        if (Error != null) throw Error;
        return Reply?.Invoke() ?? "{\"intent\":\"chitchat\",\"reply\":\"Xin chào!\"}";
    }
}

public sealed class FakePusher : INotificationPusher
{
    public int Pushed;
    /// <summary>Người nhận của từng thông báo đã đẩy (kiểm tra theo người dùng, an toàn khi test chạy song song)</summary>
    public System.Collections.Concurrent.ConcurrentBag<Guid> Users { get; } = new();
    public Task NotificationCreatedAsync(Guid userId, NotificationResponse notification, int unreadCount) { Interlocked.Increment(ref Pushed); Users.Add(userId); Notices.Add((userId, notification)); return Task.CompletedTask; }
    /// <summary>Nội dung từng thông báo đã đẩy realtime</summary>
    public System.Collections.Concurrent.ConcurrentBag<(Guid User, NotificationResponse Notice)> Notices { get; } = new();
    /// <summary>Bản thông báo đợt Admin mà từng người nhận được (kiểm tra id riêng của mỗi người)</summary>
    public System.Collections.Concurrent.ConcurrentDictionary<Guid, NotificationResponse> BroadcastReceived { get; } = new();
    /// <summary>Thông báo bị thu hồi đã báo về app của từng người</summary>
    public System.Collections.Concurrent.ConcurrentDictionary<Guid, NotificationRemovedResponse> Removed { get; } = new();
    public Task NotificationsBroadcastAsync(IReadOnlyDictionary<Guid, Guid> notificationIds, NotificationResponse notification)
    {
        Interlocked.Add(ref Pushed, notificationIds.Count);
        foreach (var (u, id) in notificationIds)
            BroadcastReceived[u] = new NotificationResponse { Id = id, BroadcastId = notification.BroadcastId, Title = notification.Title, Body = notification.Body, Type = notification.Type };
        return Task.CompletedTask;
    }
    public Task NotificationRemovedAsync(Guid userId, NotificationRemovedResponse removed) { Removed[userId] = removed; return Task.CompletedTask; }
    public Task UnreadCountChangedAsync(Guid userId, int unreadCount) => Task.CompletedTask;
}

public sealed class FakeFcm : IFcmClient
{
    public bool IsConfigured { get; set; } = true;
    public System.Collections.Concurrent.ConcurrentBag<string> Sent { get; } = new();
    /// <summary>Token trả về InvalidToken (giả lập máy đã gỡ app)</summary>
    public System.Collections.Concurrent.ConcurrentDictionary<string, bool> Invalid { get; } = new();
    public Task<FcmSendResult> SendAsync(string deviceToken, string title, string body, IReadOnlyDictionary<string, string>? data = null)
    {
        Sent.Add(deviceToken);
        return Task.FromResult(Invalid.ContainsKey(deviceToken) ? FcmSendResult.InvalidToken : FcmSendResult.Sent);
    }
}

public sealed class FakePhone : IFirebasePhoneVerifier
{
    public bool IsConfigured { get; set; } = true;
    /// <summary>idToken dạng "phone:0912345678" → hợp lệ với số đó; "bad" → lỗi</summary>
    public Task<FirebasePhoneResult> VerifyAsync(string? idToken)
    {
        if (idToken != null && idToken.StartsWith("phone:")) return Task.FromResult(new FirebasePhoneResult(true, idToken[6..], null));
        return Task.FromResult(new FirebasePhoneResult(false, null, "Mã xác thực số điện thoại không hợp lệ hoặc đã hết hạn"));
    }
}

/// <summary>HttpClient giả cho đăng nhập Google / Facebook: trả JSON theo token gửi lên.</summary>
public sealed class FakeHttpFactory : IHttpClientFactory
{
    public Func<HttpRequestMessage, HttpResponseMessage> Handler { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.BadRequest);
    public HttpClient CreateClient(string name) => new(new Stub(this)) { Timeout = TimeSpan.FromSeconds(5) };
    sealed class Stub(FakeHttpFactory f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(f.Handler(request));
    }
    public static HttpResponseMessage Json(object o) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(o), Encoding.UTF8, "application/json") };
}

// ------------------------------------------------------------------ lớp cơ sở cho test
public abstract class TestBase(DbFixture fx) : IClassFixture<DbFixture>
{
    protected readonly DbFixture Fx = fx;
    protected Fakes Fakes => Fx.Fakes;
    public static readonly Guid PlayerRole = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid OwnerRole = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid AdminRole = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public const string Password = "Passw0rd!";
    static readonly Random Rnd = new();

    /// <summary>Service mới trong scope mới (DbContext mới), giống một request.</summary>
    protected T Svc<T>() where T : notnull => Fx.Provider.CreateScope().ServiceProvider.GetRequiredService<T>();
    protected ApplicationDbContext Db() => Fx.Provider.CreateScope().ServiceProvider.GetRequiredService<ApplicationDbContext>();

    protected static string Sha(string s) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
    protected static string Uniq(string p = "u") => p + Guid.NewGuid().ToString("N")[..10];
    protected static string Phone() { lock (Rnd) return "09" + Rnd.Next(10000000, 99999999); }
    protected static DateTimeOffset Now => DateTimeOffset.UtcNow;
    /// <summary>Đầu giờ (UTC) cách hiện tại n giờ, để ca sân không trùng phút lẻ.</summary>
    /// <summary>Thời điểm cách hiện tại n phút (làm tròn tới phút).</summary>
    protected static DateTimeOffset Min(double minutes) { var t = DateTimeOffset.UtcNow.AddMinutes(minutes); return new DateTimeOffset(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0, TimeSpan.Zero); }
    /// <summary>Ca bắt đầu sau n giờ: dưới 2 giờ thì tính chính xác theo phút, từ 2 giờ trở lên làm tròn về đầu giờ.</summary>
    protected static DateTimeOffset At(double hours) => Math.Abs(hours) < 2 ? Min(hours * 60) : Hour(hours);
    protected static DateTimeOffset Hour(double hours) { var t = DateTimeOffset.UtcNow.AddHours(hours); return new DateTimeOffset(t.Year, t.Month, t.Day, t.Hour, 0, 0, TimeSpan.Zero); }

    protected async Task<T> Add<T>(T e) where T : class
    {
        await using var db = Db();
        db.Add(e);
        await db.SaveChangesAsync();
        return e;
    }

    protected async Task VerifyEmail(params Account[] users)
    {
        await using var db = Db();
        foreach (var u in users) (await db.Accounts.FindAsync(u.Id))!.IsEmailVerified = true;
        await db.SaveChangesAsync();
    }

    /// <summary>Email vé gửi cho người dùng: đúng 1 email, kèm 1 ảnh PNG cid:ticket-qr và mã vé trong nội dung</summary>
    protected void AssertTicketEmail(Account user, string subject, string qrCode)
    {
        (string To, string Subject, string Body, IReadOnlyList<EmailInlineImage>? Images) mail;
        lock (Fakes.Email.Sent) mail = Fakes.Email.Sent.Single(m => m.To == user.Email);
        Assert.Equal(subject, mail.Subject);
        Assert.Contains("cid:ticket-qr", mail.Body); Assert.Contains(qrCode, mail.Body);
        var img = Assert.Single(mail.Images!);
        Assert.Equal("ticket-qr", img.ContentId);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, img.Png[..4]);
    }

    protected async Task<Account> User(string role = "Player", decimal balance = 0, decimal frozen = 0, bool active = true, decimal fairPlay = 100m, string? password = Password, bool rated = true)
    {
        var acc = new Account
        {
            Id = Guid.NewGuid(), Username = Uniq(), Phone = Phone(), Email = Uniq("m") + "@ut.vn", FullName = "Người Test " + Rnd.Next(1000),
            PasswordHash = password == null ? "" : Sha(password), HasPassword = password != null,
            RoleId = role == "Owner" ? OwnerRole : role == "Admin" ? AdminRole : PlayerRole,
            IsActive = active, FairPlayScore = fairPlay, IsPhoneVerified = true,
            // Người chơi trong test mặc định đã làm khảo sát (bắt buộc trước khi tạo / nhận kèo, đăng ký giải)
            OnboardingCompletedAt = DateTimeOffset.UtcNow,
        };
        await using var db = Db();
        db.Add(acc);
        db.Add(new Wallet { Id = Guid.NewGuid(), UserId = acc.Id, Balance = balance, FrozenBalance = frozen });
        // Mặc định đã làm khảo sát toàn diện mọi môn: Elo cá nhân 1000 (bắt buộc trước khi vào đội, đăng ký giải)
        if (rated)
            foreach (var sportId in await db.SportCategories.Select(c => c.Id).ToListAsync())
                db.Add(PersonalRating(acc.Id, sportId));
        await db.SaveChangesAsync();
        return acc;
    }

    protected static SportRating PersonalRating(Guid userId, Guid sportId, int rating = 1000) => new()
    {
        Id = Guid.NewGuid(), OwnerType = EloRules.OwnerUser, OwnerId = userId, SportCategoryId = sportId, RatingType = EloRules.Personal, Rating = rating
    };

    /// <summary>Chạy job tính Elo như lúc đã hết hạn khiếu nại kết quả trận (16 phút sau)</summary>
    protected Task<int> ApplyRatings() => Svc<ITournamentService>().ProcessPendingRatingsAsync(DateTimeOffset.UtcNow.AddMinutes(16));

    /// <summary>Admin duyệt giải (mọi giải mới tạo đều chờ Admin duyệt rồi mới công khai, nhận đăng ký)</summary>
    protected async Task ApproveTournament(Guid tournamentId) =>
        Is(await Svc<IAdminTournamentService>().ReviewRequestAsync((await User("Admin")).Id, tournamentId, true, null), 200);

    /// <summary>Tạo giải rồi Admin duyệt luôn; trả về id giải</summary>
    protected async Task<Guid> CreateApproved(SEP490_SPORTNEXUS_BE.Services.RequestModel.CreateTournamentRequest req, Guid organizerId)
    {
        var r = await Svc<ITournamentService>().CreateTournamentAsync(organizerId, req);
        Is(r, 201);
        var id = (Guid)r.Data!.GetType().GetProperty("tournamentId")!.GetValue(r.Data)!;
        await ApproveTournament(id);
        return id;
    }

    /// <summary>Link hợp đồng thuê sân mẫu (bắt buộc khi Ban tổ chức không phải chủ sân)</summary>
    protected const string ContractUrl = "https://res.cloudinary.com/demo/raw/upload/sportnexus/tournament-docs/hop-dong.pdf";

    /// <summary>Đặt Elo cá nhân của 1 môn</summary>
    protected async Task SetElo(Guid userId, Guid sportId, int rating, int matches = 0)
    {
        await using var db = Db();
        await db.SportRatings.Where(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == userId && r.SportCategoryId == sportId)
            .ExecuteUpdateAsync(x => x.SetProperty(r => r.Rating, rating).SetProperty(r => r.RatedMatches, matches));
    }

    /// <summary>Bỏ Elo cá nhân của 1 môn (người chưa làm khảo sát toàn diện môn đó)</summary>
    protected async Task Unrate(Guid userId, Guid sportId)
    {
        await using var db = Db();
        await db.SportRatings.Where(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == userId && r.SportCategoryId == sportId).ExecuteDeleteAsync();
    }

    protected async Task<Account> Owner(decimal balance = 0, bool verified = true)
    {
        var o = await User("Owner", balance);
        if (verified) await Verify(o, UserProfileService.Approved);
        return o;
    }

    protected Task<OwnerVerification> Verify(Account owner, string status) => Add(new OwnerVerification
    {
        Id = Guid.NewGuid(), UserId = owner.Id, FullName = owner.FullName, IdNumber = "0" + Rnd.Next(10000000, 99999999) + "123",
        DateOfBirth = new DateTime(1995, 1, 1, 0, 0, 0, DateTimeKind.Utc), IdFrontImageUrl = "https://img/front.jpg", IdBackImageUrl = "https://img/back.jpg",
        SelfieImageUrl = "https://img/selfie.jpg", Status = status, CreatedAt = DateTimeOffset.UtcNow,
    });

    protected async Task<SportCategory> Sport(string? name = null, int slotMinutes = 60, string? scoring = null)
    {
        // Bóng đá, bóng rổ không đặt số người mỗi đội (như dữ liệu thật): lấy theo thể thức của môn
        bool byFormat = scoring is "FOOTBALL" or "BASKETBALL";
        var sport = await Add(new SportCategory
        {
            Id = Guid.NewGuid(), Name = name ?? Uniq("Môn "), DefaultSlotMinutes = slotMinutes, ScoringRule = scoring, MinTeamSize = byFormat ? null : 1, MaxTeamSize = byFormat ? null : 11
        });
        // Người dùng tạo trước môn này cũng mặc định đã có Elo cá nhân của môn
        await using var db = Db();
        foreach (var userId in await db.Accounts.Where(a => !db.SportRatings.Any(r => r.OwnerId == a.Id && r.SportCategoryId == sport.Id)).Select(a => a.Id).ToListAsync())
            db.Add(PersonalRating(userId, sport.Id));
        await db.SaveChangesAsync();
        return sport;
    }

    protected Task<Facility> Facility(Account owner, bool approved = true, bool locked = false, double lng = 105.85, double lat = 21.03) => Add(new Facility
    {
        Id = Guid.NewGuid(),
        OwnerId = owner.Id,
        Name = Uniq("Sân "),
        StreetAddress = "1 Đường Test",
        ProvinceCode = "01",          // Hà Nội
        WardCode = "00004",           // Phường Ba Đình (hoặc mã đã seed)
        Location = new Point(lng, lat) { SRID = 4326 },
        OpenTime = TimeSpan.FromHours(5),
        CloseTime = TimeSpan.FromHours(23),
        ApprovalStatus = approved ? FacilityApprovalStatuses.Approved : FacilityApprovalStatuses.Pending,
        IsLocked = locked,
        Phone = "0901234567",
    });

    protected Task<Court> Court(Facility f, SportCategory s, decimal price = 100_000m, string status = CourtStatuses.Active) => Add(new Court
    {
        Id = Guid.NewGuid(), FacilityId = f.Id, CategoryId = s.Id, Name = Uniq("Sân con "), DefaultPrice = price, Status = status,
    });

    protected Task<CourtSlot> Slot(Court c, DateTimeOffset start, int minutes = 60, decimal price = 100_000m, CourtSlotStatus status = CourtSlotStatus.Available) => Add(new CourtSlot
    {
        Id = Guid.NewGuid(), CourtId = c.Id, StartTime = start.ToUniversalTime(), EndTime = start.ToUniversalTime().AddMinutes(minutes), Price = price, Status = status,
    });

    /// <summary>Chủ sân đã xác minh + cơ sở đã duyệt + 1 sân con + môn.</summary>
    protected async Task<(Account owner, Facility fac, Court court, SportCategory sport)> Venue(decimal price = 100_000m)
    {
        var o = await Owner();
        var s = await Sport();
        var f = await Facility(o);
        var c = await Court(f, s, price);
        return (o, f, c, s);
    }

    protected async Task<decimal[]> WalletOf(Guid userId)
    {
        await using var db = Db();
        var w = await db.Wallets.AsNoTracking().FirstAsync(x => x.UserId == userId);
        return new[] { w.Balance, w.FrozenBalance };
    }

    protected static void Is<T>(ApiResponse<T> r, int code, string? msgPart = null)
    {
        Assert.True(r.StatusCode == code, $"Mong đợi {code}, thực tế {r.StatusCode}: {r.Message}");
        if (msgPart != null) Assert.Contains(msgPart, r.Message, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Ghi metadata của mọi test case ra JSON (đường dẫn trong biến môi trường UT_META) để sinh file Excel.</summary>
public class ZzMetadataDump
{
    [Fact]
    public void Dump()
    {
        var path = Environment.GetEnvironmentVariable("UT_META");
        if (string.IsNullOrEmpty(path)) return;
        var rows = typeof(ZzMetadataDump).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods().Select(m => (t, m, a: m.GetCustomAttribute<UTAttribute>())))
            .Where(x => x.a != null)
            .Select(x => new
            {
                Test = $"{x.t.FullName}.{x.m.Name}", Class = x.t.Name.Replace("Tests", ""), x.a!.Function, Type = x.a.Type.ToString(),
                x.a.Pre, x.a.Input, x.a.Ret, x.a.Msg, x.a.Exc,
            })
            .OrderBy(x => x.Class).ThenBy(x => x.Function).ThenBy(x => x.Test).ToList();
        File.WriteAllText(path, JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
}
