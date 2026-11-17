using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Trợ lý AI tìm sân / kèo bằng tiếng Việt tự nhiên.
    /// Gemini chỉ dùng để hiểu câu hỏi (môn, khu vực, ngày giờ, giá) và viết lời dẫn;
    /// danh sách sân trống và kèo là dữ liệu thật truy vấn từ hệ thống nên không bị bịa
    /// </summary>
    public class AiAssistantService : IAiAssistantService
    {
        public const int MaxMessageLength = 1000;
        private const int HistoryTurns = 10;
        private const int MaxMessagesPerMinute = 5;
        private const string DefaultTitle = "Cuộc trò chuyện mới";
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        private static readonly CultureInfo Vi = new("vi-VN");
        private static string Money(decimal v) => v.ToString("N0", Vi) + "đ";

        private readonly ApplicationDbContext _context;
        private readonly IGeminiClient _gemini;
        private readonly ILfgService _lfgService;
        private readonly IBookingService _bookingService;
        private readonly ILogger<AiAssistantService> _logger;

        public AiAssistantService(ApplicationDbContext context, IGeminiClient gemini, ILfgService lfgService, ILogger<AiAssistantService> logger, IBookingService bookingService)
        {
            _bookingService = bookingService;
            _context = context;
            _gemini = gemini;
            _lfgService = lfgService;
            _logger = logger;
        }

        // ================= Phiên chat =================

        public async Task<ApiResponse<AiSessionResponse?>> CreateSessionAsync(Guid userId)
        {
            var session = new AiChatSession { Id = Guid.NewGuid(), UserId = userId, SessionTitle = DefaultTitle };
            _context.AiChatSessions.Add(session);
            await _context.SaveChangesAsync();
            return Ok<AiSessionResponse?>(new AiSessionResponse { Id = session.Id, Title = session.SessionTitle, CreatedAt = session.CreatedAt }, "Tạo phiên chat thành công", 201);
        }

        public async Task<ApiResponse<List<AiSessionResponse>?>> GetSessionsAsync(Guid userId)
        {
            var sessions = await _context.AiChatSessions.AsNoTracking()
                .Where(s => s.UserId == userId && !s.IsDeleted)
                .Select(s => new AiSessionResponse
                {
                    Id = s.Id,
                    Title = s.SessionTitle,
                    CreatedAt = s.CreatedAt,
                    MessageCount = s.Logs.Count(l => !l.IsDeleted),
                    LastMessage = s.Logs.Where(l => !l.IsDeleted).OrderByDescending(l => l.CreatedAt).Select(l => l.Message).FirstOrDefault(),
                    LastMessageAt = s.Logs.Where(l => !l.IsDeleted).OrderByDescending(l => l.CreatedAt).Select(l => (DateTimeOffset?)l.CreatedAt).FirstOrDefault()
                })
                .ToListAsync();
            foreach (var s in sessions)
                if (s.LastMessage != null && s.LastMessage.Length > 80) s.LastMessage = s.LastMessage[..80] + "…";
            sessions = sessions.OrderByDescending(s => s.LastMessageAt ?? s.CreatedAt).ToList();
            return Ok<List<AiSessionResponse>?>(sessions, sessions.Count == 0 ? "Bạn chưa có cuộc trò chuyện nào với trợ lý AI" : "Success");
        }

        public async Task<ApiResponse<List<AiMessageResponse>?>> GetMessagesAsync(Guid userId, Guid sessionId)
        {
            var owned = await _context.AiChatSessions.AsNoTracking().AnyAsync(s => s.Id == sessionId && s.UserId == userId && !s.IsDeleted);
            if (!owned) return Fail<List<AiMessageResponse>?>(404, "Không tìm thấy cuộc trò chuyện");
            var logs = await _context.AiPromptLogs.AsNoTracking()
                .Where(l => l.SessionId == sessionId && !l.IsDeleted)
                .OrderBy(l => l.CreatedAt)
                .ToListAsync();
            return Ok<List<AiMessageResponse>?>(logs.Select(ToResponse).ToList());
        }

        public async Task<ApiResponse<object?>> DeleteSessionAsync(Guid userId, Guid sessionId)
        {
            var session = await _context.AiChatSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId && !s.IsDeleted);
            if (session == null) return Fail<object?>(404, "Không tìm thấy cuộc trò chuyện");
            session.IsDeleted = true;
            await _context.SaveChangesAsync();
            return Ok<object?>(null, "Đã xóa cuộc trò chuyện");
        }

        // ================= Chat =================

        public async Task<ApiResponse<AiChatResponse?>> ChatAsync(Guid userId, Guid? sessionId, AiChatRequest request)
        {
            var text = request?.Message?.Trim();
            if (string.IsNullOrEmpty(text)) return Fail<AiChatResponse?>(400, "Vui lòng nhập câu hỏi");
            if (text.Length > MaxMessageLength) return Fail<AiChatResponse?>(400, $"Câu hỏi tối đa {MaxMessageLength} ký tự");
            if (!_gemini.IsConfigured) return Fail<AiChatResponse?>(503, "Trợ lý AI chưa được cấu hình, vui lòng thử lại sau");

            AiChatSession? session;
            if (sessionId.HasValue)
            {
                session = await _context.AiChatSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId && !s.IsDeleted);
                if (session == null) return Fail<AiChatResponse?>(404, "Không tìm thấy cuộc trò chuyện");
            }
            else
            {
                session = new AiChatSession { Id = Guid.NewGuid(), UserId = userId, SessionTitle = DefaultTitle };
                _context.AiChatSessions.Add(session);
            }

            // Chống gửi dồn dập (Gemini miễn phí giới hạn số lượt mỗi phút)
            var oneMinuteAgo = DateTimeOffset.UtcNow.AddMinutes(-1);
            var recent = await _context.AiPromptLogs.CountAsync(l => l.Sender == "USER" && l.CreatedAt >= oneMinuteAgo && l.Session.UserId == userId);
            if (recent >= MaxMessagesPerMinute) return Fail<AiChatResponse?>(429, "Bạn gửi câu hỏi quá nhanh, vui lòng đợi khoảng 1 phút rồi thử lại");

            var history = sessionId.HasValue
                ? await _context.AiPromptLogs.AsNoTracking()
                    .Where(l => l.SessionId == session.Id && !l.IsDeleted)
                    .OrderByDescending(l => l.CreatedAt).Take(HistoryTurns * 2)
                    .Select(l => new { l.Sender, l.Message }).ToListAsync()
                : new();
            history.Reverse();

            var sports = await _context.SportCategories.AsNoTracking().Where(c => !c.IsDeleted).Select(c => new { c.Id, c.Name }).ToListAsync();

            // 1. Gemini hiểu câu hỏi
            GeminiResult ai;
            try
            {
                var turns = history.Select(h => (h.Sender == "USER" ? "user" : "model", h.Message)).ToList();
                turns.Add(("user", text));
                var raw = await _gemini.GenerateJsonAsync(BuildSystemPrompt(sports.Select(s => s.Name)), turns, ResponseSchema);
                ai = JsonSerializer.Deserialize<GeminiResult>(raw, Json) ?? new GeminiResult();
            }
            catch (GeminiException ex)
            {
                _logger.LogWarning(ex, "Gemini error {Status}", ex.StatusCode);
                return ex.StatusCode == 429
                    ? Fail<AiChatResponse?>(503, "Trợ lý AI đang quá tải, vui lòng thử lại sau ít phút")
                    : Fail<AiChatResponse?>(502, "Trợ lý AI tạm thời không phản hồi, vui lòng thử lại sau");
            }
            catch (Exception ex) when (ex is JsonException || ex is System.Net.Http.HttpRequestException || ex is TaskCanceledException)
            {
                _logger.LogWarning(ex, "Gemini call failed");
                return Fail<AiChatResponse?>(502, "Trợ lý AI tạm thời không phản hồi, vui lòng thử lại sau");
            }

            // 2. Chuẩn hóa ý định và tra dữ liệu thật
            var intent = NormalizeIntent(ai, sports.Select(s => (s.Id, s.Name)).ToList());
            // Câu hỏi thiếu môn / vị trí: lấy mặc định từ khảo sát người chơi (môn duy nhất hay chơi, khu vực hay chơi)
            if (intent.Intent is "SEARCH_COURT" or "SEARCH_LFG" or "SEARCH_TOURNAMENT" or "CREATE_LFG" && intent.Sport == null)
            {
                var mySports = await _context.UserSportProfiles.AsNoTracking().Where(p => p.UserId == userId && !p.IsDeleted)
                    .Select(p => new { p.SportCategoryId, p.SportCategory.Name }).Take(2).ToListAsync();
                if (mySports.Count == 1) { intent.SportCategoryId = mySports[0].SportCategoryId; intent.Sport = mySports[0].Name; }
            }
            var pref = await _context.UserPreferences.AsNoTracking().Where(p => p.UserId == userId && !p.IsDeleted)
                .Select(p => new { p.Latitude, p.Longitude }).FirstOrDefaultAsync();
            double? lat = request!.Lat ?? pref?.Latitude, lng = request.Lng ?? pref?.Longitude;
            var facilities = new List<AiFacilitySuggestion>();
            var lfgCards = new List<AiLfgSuggestion>();
            var tournaments = new List<AiTournamentSuggestion>();
            var unsupportedSport = intent.Sport != null && intent.SportCategoryId == null;
            // Giờ người dùng nhập sai (vd 24:00-26:00, 25h): không tìm, báo lại thay vì bỏ qua khung giờ và gợi ý ca khác
            var invalidClock = intent.Intent is ("SEARCH_COURT" or "SEARCH_LFG" or "CREATE_LFG") ? FindInvalidClock(text) : null;
            if (invalidClock == null && !unsupportedSport && intent.Intent == "SEARCH_COURT") facilities = await SearchCourtsAsync(intent, lat, lng);
            else if (invalidClock == null && !unsupportedSport && intent.Intent == "CREATE_LFG") facilities = LfgSlotsOnly(await SearchCourtsAsync(intent, lat, lng));
            else if (invalidClock == null && !unsupportedSport && intent.Intent == "SEARCH_LFG") lfgCards = await SearchLfgAsync(intent, lat, lng, userId);
            else if (!unsupportedSport && intent.Intent == "SEARCH_TOURNAMENT") tournaments = await SearchTournamentsAsync(intent);

            var replyText = invalidClock != null
                ? $"Khung giờ \"{invalidClock}\" không hợp lệ. Giờ chơi chỉ từ 00:00 đến 24:00 và giờ kết thúc phải sau giờ bắt đầu, bạn nhập lại giúp mình nhé."
                : unsupportedSport && intent.Intent is ("SEARCH_COURT" or "SEARCH_LFG" or "SEARCH_TOURNAMENT" or "CREATE_LFG")
                ? $"Hiện SportNexus chưa có sân / kèo cho môn {intent.Sport}. Bạn thử tìm môn khác nhé."
                : ComposeReply(ai.Reply, intent, facilities, lfgCards, tournaments);

            // 3. Lưu hội thoại
            var now = DateTimeOffset.UtcNow;
            var userLog = new AiPromptLog { Id = Guid.NewGuid(), SessionId = session.Id, Sender = "USER", Message = text, CreatedAt = now };
            var botLog = new AiPromptLog
            {
                Id = Guid.NewGuid(), SessionId = session.Id, Sender = "BOT", Message = replyText, CreatedAt = now.AddMilliseconds(1),
                IntentExtracted = JsonSerializer.Serialize(new StoredPayload { Intent = intent, Facilities = facilities, LfgCards = lfgCards, Tournaments = tournaments }, Json)
            };
            _context.AiPromptLogs.AddRange(userLog, botLog);
            if (session.SessionTitle == DefaultTitle || string.IsNullOrWhiteSpace(session.SessionTitle))
                session.SessionTitle = text.Length > 60 ? text[..60].TrimEnd() + "…" : text;
            await _context.SaveChangesAsync();

            return Ok<AiChatResponse?>(new AiChatResponse
            {
                SessionId = session.Id,
                SessionTitle = session.SessionTitle,
                UserMessage = ToResponse(userLog),
                Reply = ToResponse(botLog)
            });
        }

        // ================= Prompt =================

        private static string BuildSystemPrompt(IEnumerable<string> sports)
        {
            var today = VietnamTime.ToVietnam(DateTimeOffset.UtcNow);
            var weekday = new CultureInfo("vi-VN").DateTimeFormat.GetDayName(today.DayOfWeek);
            return $@"Bạn là trợ lý ảo của SportNexus - ứng dụng đặt sân thể thao, ghép kèo (tìm người chơi cùng) và tổ chức giải đấu tại Việt Nam.
Hôm nay là {weekday}, ngày {today:dd/MM/yyyy}, bây giờ là {today:HH:mm} (giờ Việt Nam).
Các môn thể thao có trên hệ thống: {(sports.Any() ? string.Join(", ", sports) : "(chưa có môn nào)")}.

Nhiệm vụ: đọc câu hỏi (và lịch sử trò chuyện) rồi trả về JSON theo schema.
- intent:
  + SEARCH_COURT: người dùng muốn tìm / đặt sân trống.
  + SEARCH_LFG: muốn tìm kèo có sẵn để tham gia, ""đánh vãng lai"".
  + CREATE_LFG: muốn tự mở / tạo kèo để tìm thêm người chơi cùng (vd ""tạo kèo cầu lông thứ 7, cần thêm 3 người"").
- slotsNeeded: số người cần tìm thêm khi CREATE_LFG (vd ""cần thêm 3 người"" = 3); null nếu không nói.
  + SEARCH_TOURNAMENT: muốn tìm giải đấu để tham gia.
  + APP_HELP: hỏi cách dùng ứng dụng (đặt sân, hủy, hoàn tiền, ví, nạp / rút tiền, ghép kèo, giải đấu, Fair Play, tài khoản...).
  + OTHER: chào hỏi hoặc câu hỏi khác.
- sport: nếu môn người dùng nói có trong danh sách trên thì ghi đúng tên trong danh sách (chọn môn gần nghĩa nhất, ví dụ ""đá banh"" = Bóng đá); nếu không có trong danh sách thì vẫn ghi tên môn người dùng nói (vd ""Cầu lông""); null nếu không nói môn.
- location: khu vực / quận / tên sân người dùng nhắc (vd ""Quận 7"", ""Thủ Đức"", ""gần FPT""); null nếu không nói.
- date: ngày chơi dạng yyyy-MM-dd, tự quy đổi ""hôm nay"", ""mai"", ""thứ 7 này"", ""cuối tuần""(= thứ 7 gần nhất); null nếu không nói.
- timeFrom / timeTo: khung giờ bắt đầu HH:mm. ""sáng"" = 05:00-11:00, ""trưa"" = 11:00-13:00, ""chiều"" = 13:00-17:00, ""tối"" = 17:00-22:00, ""7h tối"" = 19:00-19:00. null nếu không nói.
- maxPrice: giá tối đa mỗi giờ (với sân) hoặc mỗi người (với kèo), đơn vị đồng (""100k"" = 100000); null nếu không nói.
- Nếu người dùng nói tiếp ý trước (vd ""còn tối mai thì sao?"") thì giữ các điều kiện cũ trong lịch sử và chỉ đổi phần được nhắc.
- reply: câu trả lời tiếng Việt, thân thiện, ngắn gọn, xưng ""mình"", gọi người dùng là ""bạn"".
  + Với SEARCH_COURT / SEARCH_LFG / SEARCH_TOURNAMENT / CREATE_LFG: chỉ viết 1 câu dẫn nhắc lại điều kiện tìm. TUYỆT ĐỐI không tự liệt kê tên sân, giá hay giờ trống (hệ thống sẽ tự gắn kết quả thật).
  + Với APP_HELP: trả lời dựa trên kiến thức dưới đây, không bịa thêm chính sách.
  + Câu hỏi ngoài thể thao / ứng dụng: lịch sự từ chối và gợi ý những gì bạn giúp được.

Kiến thức về SportNexus:
- Đặt sân: chọn cơ sở → chọn sân con và ca (thời lượng ca tùy môn, thường 60 phút, bóng đá thường 90 phút) → thanh toán bằng ví. Có thể đặt nhiều ca liên tiếp (tối đa 24 ca).
- Chia tiền: người đặt trả phần của mình, mời bạn bè góp phần còn lại trong 30 phút; quá hạn chưa đủ thì đơn tự hủy và hoàn tiền.
- Hủy đặt sân: trước giờ chơi từ 24 giờ trở lên hoàn 100%, dưới 24 giờ không hoàn tiền. Tiền được giữ an toàn tới 24 giờ sau khi chơi xong (hạn khiếu nại) mới chuyển cho chủ sân.
- Ví: nạp tiền qua chuyển khoản / quét mã VietQR (PayOS), tối thiểu 10.000đ. Số dư của người chơi chỉ dùng để thanh toán trong SportNexus, không rút ra ngân hàng; chỉ chủ sân rút doanh thu (tối thiểu 50.000đ, Admin duyệt).
- Ghép kèo (LFG): chủ kèo đặt sân rồi mở kèo tìm người (trợ lý có thể gợi ý ca trống và mở kèo giúp khi người dùng xác nhận; kèo phải mở trước giờ chơi ít nhất 2 ngày); người chơi nhận suất, tiền phần mình được giữ và tính vào tiền sân. Kèo chốt người 48 giờ trước giờ chơi: chưa đủ thì tự hủy và hoàn tiền; rời kèo trước mốc chốt được hoàn 100%, sau mốc chốt không hoàn. Hệ thống gợi ý kèo hợp với trình độ, lịch rảnh và khu vực bạn khai trong khảo sát.
- Fair Play: sau trận người chơi chấm nhau 1-5 sao; vắng mặt / đến trễ / hủy sát giờ bị trừ điểm; điểm quá thấp sẽ không nhận được suất ghép kèo.
- Giải đấu: chủ sân tổ chức tại sân mình, hoặc người chơi gửi yêu cầu tổ chức để Admin duyệt. Giải có cấp Ao làng (không xét Elo), Bán chuyên và Chuyên nghiệp (xét Elo). Đánh đơn đăng ký cá nhân; môn đồng đội và đánh đôi phải có đội. Lệ phí được giữ tới khi giải kết thúc. Elo chỉ thay đổi qua trận giải.
- Có vấn đề với sân / đơn đặt: gửi khiếu nại trong mục Khiếu nại, chủ sân và Admin sẽ xử lý, có thể được hoàn tiền.";
        }

        private static readonly object ResponseSchema = new
        {
            type = "OBJECT",
            properties = new Dictionary<string, object>
            {
                ["intent"] = new { type = "STRING", @enum = new[] { "SEARCH_COURT", "SEARCH_LFG", "SEARCH_TOURNAMENT", "CREATE_LFG", "APP_HELP", "OTHER" } },
                ["slotsNeeded"] = new { type = "NUMBER", nullable = true },
                ["sport"] = new { type = "STRING", nullable = true },
                ["location"] = new { type = "STRING", nullable = true },
                ["date"] = new { type = "STRING", nullable = true },
                ["timeFrom"] = new { type = "STRING", nullable = true },
                ["timeTo"] = new { type = "STRING", nullable = true },
                ["maxPrice"] = new { type = "NUMBER", nullable = true },
                ["reply"] = new { type = "STRING" }
            },
            required = new[] { "intent", "reply" }
        };

        private class GeminiResult
        {
            public string? Intent { get; set; }
            public string? Sport { get; set; }
            public string? Location { get; set; }
            public string? Date { get; set; }
            public string? TimeFrom { get; set; }
            public string? TimeTo { get; set; }
            public decimal? MaxPrice { get; set; }
            public decimal? SlotsNeeded { get; set; }
            public string? Reply { get; set; }
        }

        private class StoredPayload
        {
            public AiIntent? Intent { get; set; }
            public List<AiFacilitySuggestion> Facilities { get; set; } = new();
            public List<AiLfgSuggestion> LfgCards { get; set; } = new();
            public List<AiTournamentSuggestion> Tournaments { get; set; } = new();
        }

        private static AiIntent NormalizeIntent(GeminiResult ai, List<(Guid Id, string Name)> sports)
        {
            var intent = (ai.Intent ?? "OTHER").Trim().ToUpperInvariant();
            if (intent is not ("SEARCH_COURT" or "SEARCH_LFG" or "SEARCH_TOURNAMENT" or "CREATE_LFG" or "APP_HELP" or "OTHER")) intent = "OTHER";
            var result = new AiIntent
            {
                Intent = intent, Location = Clean(ai.Location), MaxPrice = ai.MaxPrice > 0 ? ai.MaxPrice : null,
                SlotsNeeded = intent == "CREATE_LFG" && ai.SlotsNeeded is >= 1 and <= 30 ? (int)ai.SlotsNeeded.Value : null
            };

            if (!string.IsNullOrWhiteSpace(ai.Sport))
            {
                var key = RemoveDiacritics(ai.Sport).ToLowerInvariant();
                var match = sports.FirstOrDefault(s => RemoveDiacritics(s.Name).ToLowerInvariant() == key);
                if (match == default) match = sports.FirstOrDefault(s => RemoveDiacritics(s.Name).ToLowerInvariant().Contains(key) || key.Contains(RemoveDiacritics(s.Name).ToLowerInvariant()));
                // Không khớp môn nào trên hệ thống: giữ tên môn, không tìm (tránh gợi ý nhầm sân môn khác)
                if (match != default) { result.SportCategoryId = match.Id; result.Sport = match.Name; }
                else result.Sport = ai.Sport.Trim();
            }
            if (DateTime.TryParseExact(ai.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Date >= VietnamTime.Today)
                result.Date = d.ToString("yyyy-MM-dd");
            if (TimeSpan.TryParse(ai.TimeFrom, CultureInfo.InvariantCulture, out var tf) && tf < TimeSpan.FromDays(1)) result.TimeFrom = tf.ToString(@"hh\:mm");
            if (TimeSpan.TryParse(ai.TimeTo, CultureInfo.InvariantCulture, out var tt) && tt < TimeSpan.FromDays(1)) result.TimeTo = tt.ToString(@"hh\:mm");
            return result;
        }

        private static readonly System.Text.RegularExpressions.Regex ClockRegex =
            new(@"(?<!\d)(\d{1,2})\s*(?::|h|giờ)\s*(\d{1,2})?(?:\s*(?:-|–|đến|tới)\s*(\d{1,2})\s*(?::|h|giờ)?\s*(\d{1,2})?)?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>Giờ sai trong câu người dùng: giờ &gt; 24, phút &gt; 59, quá 24:00, hoặc khoảng giờ kết thúc không sau giờ bắt đầu. Trả đoạn giờ sai hoặc null</summary>
        private static string? FindInvalidClock(string text)
        {
            foreach (System.Text.RegularExpressions.Match m in ClockRegex.Matches(text))
            {
                static int? Minutes(System.Text.RegularExpressions.Group h, System.Text.RegularExpressions.Group mi)
                {
                    if (!h.Success) return null;
                    int hour = int.Parse(h.Value), min = mi.Success ? int.Parse(mi.Value) : 0;
                    return hour > 24 || min > 59 || (hour == 24 && min > 0) ? -1 : hour * 60 + min;
                }
                var start = Minutes(m.Groups[1], m.Groups[2]);
                var end = Minutes(m.Groups[3], m.Groups[4]);
                if (start == -1 || end == -1 || start == 24 * 60 || (start.HasValue && end.HasValue && end <= start)) return m.Value.Trim();
            }
            return null;
        }

        private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) || s.Trim().ToLowerInvariant() is "null" or "none" ? null : s.Trim();

        // ================= Tra cứu dữ liệu thật =================

        /// <summary>Khoảng thời gian tìm (UTC) theo ngày + khung giờ; không nói ngày thì tìm 7 ngày tới</summary>
        private static (DateTimeOffset From, DateTimeOffset To, TimeSpan? TimeFrom, TimeSpan? TimeTo) Window(AiIntent intent)
        {
            var now = DateTimeOffset.UtcNow;
            TimeSpan? tf = intent.TimeFrom != null ? TimeSpan.Parse(intent.TimeFrom) : null;
            TimeSpan? tt = intent.TimeTo != null ? TimeSpan.Parse(intent.TimeTo) : null;
            if (tf.HasValue && !tt.HasValue) tt = tf.Value.Add(TimeSpan.FromHours(2));
            if (!tf.HasValue && tt.HasValue) tf = tt.Value.Add(TimeSpan.FromHours(-2));
            if (tf.HasValue && tt.HasValue && tt < tf) (tf, tt) = (tt, tf);

            DateTimeOffset from, to;
            if (intent.Date != null)
            {
                var day = DateTime.ParseExact(intent.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                from = VietnamTime.StartOfDayUtc(day); to = VietnamTime.StartOfDayUtc(day.AddDays(1));
            }
            else { from = now; to = VietnamTime.StartOfDayUtc(VietnamTime.Today.AddDays(8)); }
            if (from < now) from = now;
            return (from, to, tf, tt);
        }

        private static bool InTimeRange(DateTimeOffset start, TimeSpan? tf, TimeSpan? tt)
        {
            if (!tf.HasValue) return true;
            var t = VietnamTime.ToVietnam(start).TimeOfDay;
            return t >= tf.Value && t <= tt!.Value;
        }

        private async Task<List<AiFacilitySuggestion>> SearchCourtsAsync(AiIntent intent, double? lat, double? lng)
        {
            var (from, to, tf, tt) = Window(intent);
            var query = _context.CourtSlots.AsNoTracking()
                .Where(s => !s.IsDeleted && s.Status == CourtSlotStatus.Available && s.StartTime >= from && s.StartTime < to
                    && !s.Court.IsDeleted && s.Court.Status == CourtStatuses.Active
                    && !s.Court.Facility.IsDeleted && !s.Court.Facility.IsLocked
                    && s.Court.Facility.ApprovalStatus == FacilityApprovalStatuses.Approved
                    && s.Court.Facility.Status == FacilityStatuses.Active);
            if (intent.SportCategoryId.HasValue) query = query.Where(s => s.Court.CategoryId == intent.SportCategoryId.Value);
            if (intent.MaxPrice.HasValue) query = query.Where(s => s.Price <= intent.MaxPrice.Value);

            var rows = await query.OrderBy(s => s.StartTime).Take(2000)
                .Select(s => new
                {
                    s.Id, s.CourtId, CourtName = s.Court.Name, s.StartTime, s.EndTime, s.Price,
                    FacilityId = s.Court.FacilityId, FacilityName = s.Court.Facility.Name, s.Court.Facility.StreetAddress,
                    SportName = s.Court.Category.Name, Location = s.Court.Facility.Location
                })
                .ToListAsync();

            rows = rows.Where(r => InTimeRange(r.StartTime, tf, tt)).ToList();
            if (intent.Location != null)
            {
                var key = Normalize(intent.Location);
                rows = rows.Where(r => Normalize(r.FacilityName + " " + r.StreetAddress).Contains(key)).ToList();
            }

            var groups = rows.GroupBy(r => r.FacilityId).Select(g =>
            {
                var first = g.First();
                double? dist = lat.HasValue && lng.HasValue && first.Location != null ? DistanceKm(lat.Value, lng.Value, first.Location.Y, first.Location.X) : null;
                return new
                {
                    Distance = dist,
                    Earliest = g.Min(x => x.StartTime),
                    Item = new AiFacilitySuggestion
                    {
                        FacilityId = g.Key, FacilityName = first.FacilityName, Address = first.StreetAddress, SportName = first.SportName,
                        MinPrice = g.Min(x => x.Price),
                        Slots = g.OrderBy(x => x.StartTime).ThenBy(x => x.Price).Take(6).Select(x => new AiSlotSuggestion
                        {
                            CourtSlotId = x.Id, CourtId = x.CourtId, CourtName = x.CourtName, StartTime = x.StartTime, EndTime = x.EndTime, Price = x.Price
                        }).ToList()
                    }
                };
            });
            var ordered = lat.HasValue && lng.HasValue
                ? groups.OrderBy(g => g.Distance ?? double.MaxValue).ThenBy(g => g.Earliest)
                : groups.OrderBy(g => g.Earliest).ThenBy(g => g.Item.MinPrice);
            return ordered.Take(5).Select(g => g.Item).ToList();
        }

        private async Task<List<AiLfgSuggestion>> SearchLfgAsync(AiIntent intent, double? lat, double? lng, Guid userId)
        {
            var (from, to, tf, tt) = Window(intent);
            var res = await _lfgService.SearchAsync(new LfgSearchRequest
            {
                CategoryId = intent.SportCategoryId,
                FromTime = from,
                ToTime = to,
                MaxPricePerPerson = intent.MaxPrice,
                Lat = lat, Lng = lng, RadiusKm = lat.HasValue && lng.HasValue ? 30 : null,
                SortBy = lat.HasValue && lng.HasValue ? "nearest" : null,
                Page = 1, PageSize = 50
            }, userId);
            var items = res.Data?.Items ?? new List<LfgCardSummaryResponse>();
            items = items.Where(c => InTimeRange(c.StartTime, tf, tt)).ToList();
            if (intent.Location != null)
            {
                var key = Normalize(intent.Location);
                items = items.Where(c => Normalize(c.FacilityName + " " + c.FacilityAddress).Contains(key)).ToList();
            }
            return items.Take(5).Select(c => new AiLfgSuggestion
            {
                LfgCardId = c.Id, FacilityName = c.FacilityName, FacilityAddress = c.FacilityAddress, SportName = c.SportName,
                HostName = c.HostName, StartTime = c.StartTime, EndTime = c.EndTime, RemainingSlots = c.RemainingSlots,
                PricePerPerson = c.PricePerPerson, SkillLevelTag = c.SkillLevelTag
            }).ToList();
        }

        // ================= Ghép câu trả lời =================

        private static string ComposeReply(string? aiReply, AiIntent intent, List<AiFacilitySuggestion> facilities, List<AiLfgSuggestion> lfg, List<AiTournamentSuggestion> tournaments)
        {
            var intro = string.IsNullOrWhiteSpace(aiReply) ? "Mình đã tìm giúp bạn." : aiReply.Trim();
            if (intent.Intent is "APP_HELP" or "OTHER") return intro;

            var sb = new StringBuilder(intro);
            if (intent.Intent == "CREATE_LFG")
            {
                if (facilities.Count == 0)
                {
                    sb.Append("\n\nHiện chưa có ca trống phù hợp để mở kèo (kèo phải mở trước giờ chơi ít nhất 2 ngày). Bạn thử ngày xa hơn, khung giờ hoặc khu vực khác nhé.");
                    return sb.ToString();
                }
                sb.Append($"\n\nMình tìm được {facilities.Count} cơ sở còn ca trống để mở kèo:");
                var i = 0;
                foreach (var f in facilities)
                {
                    sb.Append($"\n{++i}. {f.FacilityName}{(string.IsNullOrWhiteSpace(f.Address) ? "" : " - " + f.Address)} ({f.SportName})");
                    foreach (var s in f.Slots.Take(3))
                        sb.Append($"\n   • {s.CourtName}: {VietnamTime.Format(s.StartTime, "HH:mm")}-{VietnamTime.Format(s.EndTime, "HH:mm dd/MM")} - {Money(s.Price)}");
                }
                sb.Append(intent.SlotsNeeded.HasValue
                    ? $"\n\nBạn chọn ca bên dưới, mình sẽ đặt sân và mở kèo tìm thêm {intent.SlotsNeeded} người nhé."
                    : "\n\nBạn chọn ca và số người cần tìm thêm, mình sẽ đặt sân và mở kèo nhé.");
            }
            else if (intent.Intent == "SEARCH_COURT")
            {
                if (facilities.Count == 0)
                {
                    sb.Append("\n\nTiếc quá, hiện chưa có sân trống phù hợp");
                    sb.Append(intent.Location != null ? $" ở khu vực \"{intent.Location}\"" : "");
                    sb.Append(". Bạn thử đổi ngày, khung giờ, khu vực hoặc tăng mức giá xem sao nhé.");
                    return sb.ToString();
                }
                sb.Append($"\n\nMình tìm được {facilities.Count} cơ sở còn ca trống:");
                var i = 0;
                foreach (var f in facilities)
                {
                    sb.Append($"\n{++i}. {f.FacilityName}{(string.IsNullOrWhiteSpace(f.Address) ? "" : " - " + f.Address)} ({f.SportName}, từ {Money(f.MinPrice)}/giờ)");
                    foreach (var s in f.Slots.Take(3))
                        sb.Append($"\n   • {s.CourtName}: {VietnamTime.Format(s.StartTime, "HH:mm")}-{VietnamTime.Format(s.EndTime, "HH:mm dd/MM")} - {Money(s.Price)}");
                }
                sb.Append("\n\nBạn chọn ca muốn đặt bên dưới nhé.");
            }
            else if (intent.Intent == "SEARCH_LFG")
            {
                if (lfg.Count == 0)
                {
                    sb.Append("\n\nHiện chưa có kèo nào còn suất phù hợp. Bạn có thể tự tạo kèo để tìm người chơi cùng nhé.");
                    return sb.ToString();
                }
                sb.Append($"\n\nMình tìm được {lfg.Count} kèo còn suất:");
                var i = 0;
                foreach (var c in lfg)
                    sb.Append($"\n{++i}. {c.SportName} tại {c.FacilityName} - {VietnamTime.Format(c.StartTime, "HH:mm dd/MM")}, còn {c.RemainingSlots} suất, {Money(c.PricePerPerson)}/người{(string.IsNullOrWhiteSpace(c.SkillLevelTag) ? "" : ", trình độ " + c.SkillLevelTag)}");
                sb.Append("\n\nBạn bấm vào kèo để xem chi tiết và nhận suất nhé.");
            }
            else if (intent.Intent == "SEARCH_TOURNAMENT")
            {
                if (tournaments.Count == 0)
                {
                    sb.Append("\n\nHiện chưa có giải nào đang mở đăng ký phù hợp. Bạn thử môn khác hoặc quay lại sau nhé.");
                    return sb.ToString();
                }
                sb.Append($"\n\nMình tìm được {tournaments.Count} giải đang mở đăng ký:");
                var i = 0;
                foreach (var t in tournaments)
                    sb.Append($"\n{++i}. {t.Name} ({t.SportName}) tại {t.FacilityName}"
                        + (t.StartDate.HasValue ? $", khai mạc {VietnamTime.Format(t.StartDate.Value, "dd/MM")}" : "")
                        + $", {TierLabel(t.Tier)}, lệ phí từ {Money(t.MinEntryFee)}");
                sb.Append("\n\nBạn bấm vào giải để xem các bảng đấu và đăng ký nhé.");
            }
            return sb.ToString();
        }

        private static string TierLabel(string tier) => tier switch { "SEMI_PRO" => "bán chuyên", "PRO" => "chuyên nghiệp", _ => "ao làng" };

        /// <summary>Giải tổng đang mở đăng ký (đã duyệt, không khóa), đúng môn và từ ngày người dùng hỏi (nếu có)</summary>
        private async Task<List<AiTournamentSuggestion>> SearchTournamentsAsync(AiIntent intent)
        {
            var now = DateTimeOffset.UtcNow;
            var query = _context.Tournaments.AsNoTracking().Where(t => t.ParentTournamentId == null && !t.IsDeleted && !t.IsLocked
                && t.ApprovalStatus == SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments.TournamentApprovalStatuses.Approved
                && t.Purpose != SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments.TournamentPurposes.Internal
                && _context.Tournaments.Any(c => c.ParentTournamentId == t.Id && !c.IsDeleted && c.Status == TournamentStatus.OPEN
                    && (c.RegistrationDeadline == null || c.RegistrationDeadline > now)));
            if (intent.SportCategoryId.HasValue) query = query.Where(t => t.CategoryId == intent.SportCategoryId);
            if (DateTime.TryParseExact(intent.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            {
                var from = new DateTimeOffset(d, VietnamTime.Offset);
                query = query.Where(t => t.StartDate == null || t.StartDate >= from);
            }
            return await query.OrderBy(t => t.StartDate).Take(5).Select(t => new AiTournamentSuggestion
            {
                TournamentId = t.Id, Name = t.Name, FacilityName = t.Facility.Name, StartDate = t.StartDate, RegistrationDeadline = t.RegistrationDeadline, Tier = t.Tier,
                SportName = _context.SportCategories.Where(c => c.Id == t.CategoryId).Select(c => c.Name).FirstOrDefault(),
                MinEntryFee = _context.Tournaments.Where(c => c.ParentTournamentId == t.Id && !c.IsDeleted).Min(c => (decimal?)c.EntryFee) ?? 0
            }).ToListAsync();
        }

        /// <summary>
        /// Đặt sân theo gợi ý của AI: ca phải nằm trong danh sách AI vừa trả lời trong chính cuộc trò chuyện của người dùng.
        /// AI chỉ gợi ý; việc giữ tiền / xác nhận đơn đi qua luồng đặt sân chuẩn (số dư, luật hủy, QR)
        /// </summary>
        /// <summary>Chỉ giữ các ca mở kèo được (bắt đầu sau mốc chốt người 2 ngày)</summary>
        private static List<AiFacilitySuggestion> LfgSlotsOnly(List<AiFacilitySuggestion> facilities)
        {
            var earliest = DateTimeOffset.UtcNow + BookingSettlementService.LfgFillDeadline;
            foreach (var f in facilities) f.Slots = f.Slots.Where(s => s.StartTime > earliest).ToList();
            return facilities.Where(f => f.Slots.Count > 0).ToList();
        }

        /// <summary>
        /// Người dùng xác nhận mở kèo ở 1 ca trong danh sách AI vừa gợi ý: đi qua luồng tạo kèo chuẩn (đặt sân, giữ tiền, thông báo người phù hợp).
        /// Số người cần tìm lấy từ yêu cầu, không có thì lấy theo câu hỏi người dùng
        /// </summary>
        public async Task<ApiResponse<object?>> ConfirmLfgAsync(Guid userId, Guid messageId, AiConfirmLfgRequest request)
        {
            var (payload, error) = await LoadSuggestionAsync(userId, messageId, request?.CourtSlotId ?? Guid.Empty);
            if (error != null) return error;
            int? slots = request!.SlotsNeeded ?? payload!.Intent?.SlotsNeeded;
            if (slots == null) return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng chọn số người cần tìm thêm cho kèo (slotsNeeded)." };
            var res = await _lfgService.CreateAsync(userId, new CreateLfgRequest
            {
                CourtSlotId = request.CourtSlotId, SlotsNeeded = slots.Value, SkillLevelTag = request.SkillLevelTag, Description = request.Description
            });
            return new ApiResponse<object?> { StatusCode = res.StatusCode, Message = res.Message, Data = res.Data };
        }

        /// <summary>Gợi ý của AI thuộc cuộc trò chuyện của người dùng và có ca courtSlotId; trả về lỗi nếu không</summary>
        private async Task<(StoredPayload? Payload, ApiResponse<object?>? Error)> LoadSuggestionAsync(Guid userId, Guid messageId, Guid courtSlotId)
        {
            var log = await _context.AiPromptLogs.AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == messageId && l.Sender == "BOT" && !l.IsDeleted && l.Session.UserId == userId && !l.Session.IsDeleted);
            if (log == null) return (null, new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy gợi ý của trợ lý AI" });
            StoredPayload? payload = null;
            try { payload = string.IsNullOrWhiteSpace(log.IntentExtracted) ? null : JsonSerializer.Deserialize<StoredPayload>(log.IntentExtracted, Json); }
            catch (JsonException) { }
            if (payload?.Facilities.Any(f => f.Slots.Any(s => s.CourtSlotId == courtSlotId)) != true)
                return (null, new ApiResponse<object?> { StatusCode = 400, Message = "Ca sân này không có trong danh sách trợ lý AI đã gợi ý" });
            return (payload, null);
        }

        public async Task<ApiResponse<object?>> ConfirmBookingAsync(Guid userId, Guid messageId, Guid courtSlotId)
        {
            var (_, error) = await LoadSuggestionAsync(userId, messageId, courtSlotId);
            if (error != null) return error;
            return await _bookingService.CreateBookingAsync(userId, new CreateBookingRequest { CourtSlotId = courtSlotId });
        }

        // ================= Tiện ích =================

        private static AiMessageResponse ToResponse(AiPromptLog l)
        {
            var r = new AiMessageResponse { Id = l.Id, SessionId = l.SessionId, Sender = l.Sender, Message = l.Message, CreatedAt = l.CreatedAt };
            if (l.Sender == "BOT" && !string.IsNullOrWhiteSpace(l.IntentExtracted))
            {
                try
                {
                    var p = JsonSerializer.Deserialize<StoredPayload>(l.IntentExtracted, Json);
                    if (p != null) { r.Intent = p.Intent; r.Facilities = p.Facilities ?? new(); r.LfgCards = p.LfgCards ?? new(); r.Tournaments = p.Tournaments ?? new(); }
                }
                catch (JsonException) { /* bản ghi cũ dạng khác */ }
            }
            return r;
        }

        private static string Normalize(string s) => RemoveDiacritics(s).ToLowerInvariant().Replace("quan ", "q").Replace("q.", "q").Replace(" ", "");

        private static string RemoveDiacritics(string s)
        {
            var formD = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in formD)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC).Replace('đ', 'd').Replace('Đ', 'D');
        }

        private static double DistanceKm(double lat1, double lng1, double lat2, double lng2)
        {
            const double R = 6371;
            double dLat = (lat2 - lat1) * Math.PI / 180, dLng = (lng2 - lng1) * Math.PI / 180;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
            return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }

        private static ApiResponse<T> Ok<T>(T data, string message = "Success", int code = 200) => new() { StatusCode = code, Message = message, Data = data };
        private static ApiResponse<T> Fail<T>(int code, string message) => new() { StatusCode = code, Message = message, Data = default };
    }
}
