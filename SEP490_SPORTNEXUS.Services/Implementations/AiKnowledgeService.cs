using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>Admin quản lý nội dung trợ lý AI; thay đổi có hiệu lực từ câu hỏi kế tiếp</summary>
    public class AiKnowledgeService : IAiKnowledgeService
    {
        private const string Table = "AiKnowledgeEntries";
        private const int MaxTitleLength = 255, MaxContentLength = 4000, MaxStatDays = 366;
        private static readonly string[] Kinds = { AiKnowledgeEntry.Greeting, AiKnowledgeEntry.Suggestion, AiKnowledgeEntry.Answer, AiKnowledgeEntry.Knowledge };

        private readonly ApplicationDbContext _context;

        public AiKnowledgeService(ApplicationDbContext context)
        {
            _context = context;
        }

        private static ApiResponse<T> Res<T>(int code, string message, T data = default!) => new() { StatusCode = code, Message = message, Data = data };

        private static object Audit(AiKnowledgeEntry e) => new { e.Id, e.Kind, e.Title, e.Content, e.IsActive, e.DisplayOrder };

        private static AiKnowledgeEntryResponse ToResponse(AiKnowledgeEntry e, int usedCount = 0)
        {
            var origin = AiKnowledge.Defaults.FirstOrDefault(d => d.Key == e.DefaultKey);
            return new()
            {
                Id = e.Id, Kind = e.Kind, Title = e.Title, Content = e.Content, RenderedContent = AiKnowledge.Render(e.Content), IsActive = e.IsActive,
                DisplayOrder = e.DisplayOrder, DefaultTitle = origin?.Title, DefaultContent = origin?.Content, UsedCount = usedCount, UpdatedAt = e.UpdatedAt
            };
        }

        public Task<int> EnsureDefaultsAsync() => AiKnowledge.EnsureDefaultsAsync(_context);

        // ================= Nội dung =================

        public async Task<ApiResponse<List<AiKnowledgeEntryResponse>>> GetEntriesAsync(string? kind)
        {
            kind = string.IsNullOrWhiteSpace(kind) ? null : kind.Trim().ToUpperInvariant();
            if (kind != null && !Kinds.Contains(kind)) return Res(400, $"kind chỉ nhận: {string.Join(", ", Kinds)}", new List<AiKnowledgeEntryResponse>());
            var entries = await _context.AiKnowledgeEntries.AsNoTracking().Where(e => !e.IsDeleted && (kind == null || e.Kind == kind)).ToListAsync();
            var used = await _context.AiPromptLogs.Where(l => l.AnswerEntryId != null).GroupBy(l => l.AnswerEntryId!.Value)
                .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);
            return Res(200, "Success", entries.OrderBy(e => Array.IndexOf(Kinds, e.Kind)).ThenBy(e => e.DisplayOrder).ThenBy(e => e.CreatedAt)
                .Select(e => ToResponse(e, used.GetValueOrDefault(e.Id))).ToList());
        }

        /// <summary>Chuẩn hóa và kiểm tra tiêu đề + nội dung theo loại; Error = null là hợp lệ</summary>
        private async Task<(string? Error, int Code, string Title, string Content)> ReadAsync(AiKnowledgeEntryRequest? r, string kind, Guid? id)
        {
            // Tiêu đề nằm trên 1 dòng: xuống dòng trong tiêu đề làm lẫn với mục khác trong hướng dẫn gửi AI
            var title = string.Join(' ', (r?.Title ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var content = kind == AiKnowledgeEntry.Suggestion ? "" : r?.Content?.Trim() ?? "";
            string label = kind switch { AiKnowledgeEntry.Answer => "câu hỏi", AiKnowledgeEntry.Suggestion => "câu gợi ý", AiKnowledgeEntry.Greeting => "tên", _ => "chủ đề" };
            if (title.Length == 0) return ($"Vui lòng nhập {label}", 400, title, content);
            if (title.Length > MaxTitleLength) return ($"Phần {label} tối đa {MaxTitleLength} ký tự", 400, title, content);
            if (content.Length == 0 && kind != AiKnowledgeEntry.Suggestion) return ("Vui lòng nhập nội dung", 400, title, content);
            if (content.Length > MaxContentLength) return ($"Nội dung tối đa {MaxContentLength} ký tự", 400, title, content);
            var unknown = AiKnowledge.UnknownPlaceholder(content);
            if (unknown != null) return ($"Không có biến \"{unknown}\", vui lòng chọn trong danh sách biến", 400, title, content);
            var lower = title.ToLower();
            if (await _context.AiKnowledgeEntries.AnyAsync(e => !e.IsDeleted && e.Kind == kind && e.Id != id && e.Title.ToLower() == lower))
                return ($"Đã có {label} \"{title}\"", 409, title, content);
            return (null, 200, title, content);
        }

        public async Task<ApiResponse<AiKnowledgeEntryResponse?>> CreateEntryAsync(Guid adminId, AiKnowledgeEntryRequest? request)
        {
            var kind = request?.Kind?.Trim().ToUpperInvariant() ?? "";
            if (kind == AiKnowledgeEntry.Greeting) return Res<AiKnowledgeEntryResponse?>(400, "Chỉ có 1 lời chào, hãy sửa lời chào đang có");
            if (!Kinds.Contains(kind))
                return Res<AiKnowledgeEntryResponse?>(400, $"kind chỉ nhận: {AiKnowledgeEntry.Knowledge}, {AiKnowledgeEntry.Answer}, {AiKnowledgeEntry.Suggestion}");
            var (error, code, title, content) = await ReadAsync(request, kind, null);
            if (error != null) return Res<AiKnowledgeEntryResponse?>(code, error);

            var entry = new AiKnowledgeEntry
            {
                Id = Guid.NewGuid(), Kind = kind, Title = title, Content = content, IsActive = request!.IsActive ?? true,
                DisplayOrder = request.DisplayOrder ?? (await _context.AiKnowledgeEntries.Where(e => !e.IsDeleted).MaxAsync(e => (int?)e.DisplayOrder) ?? 0) + 1
            };
            _context.AiKnowledgeEntries.Add(entry);
            AuditTrail.Add(_context, adminId, AuditTrail.CreateAiKnowledge, Table, null, Audit(entry));
            await _context.SaveChangesAsync();
            return Res<AiKnowledgeEntryResponse?>(201, "Đã thêm, trợ lý áp dụng từ câu hỏi kế tiếp", ToResponse(entry));
        }

        public async Task<ApiResponse<AiKnowledgeEntryResponse?>> UpdateEntryAsync(Guid adminId, Guid id, AiKnowledgeEntryRequest? request)
        {
            var entry = await _context.AiKnowledgeEntries.FirstOrDefaultAsync(e => e.Id == id && !e.IsDeleted);
            if (entry == null) return Res<AiKnowledgeEntryResponse?>(404, "Không tìm thấy nội dung");
            if (!string.IsNullOrWhiteSpace(request?.Kind) && !request.Kind.Trim().Equals(entry.Kind, StringComparison.OrdinalIgnoreCase))
                return Res<AiKnowledgeEntryResponse?>(400, "Không đổi được loại nội dung");
            var (error, code, title, content) = await ReadAsync(request, entry.Kind, id);
            if (error != null) return Res<AiKnowledgeEntryResponse?>(code, error);

            var before = Audit(entry);
            entry.Title = title; entry.Content = content;
            entry.IsActive = request!.IsActive ?? entry.IsActive;
            entry.DisplayOrder = request.DisplayOrder ?? entry.DisplayOrder;
            entry.UpdatedAt = DateTimeOffset.UtcNow;
            AuditTrail.Add(_context, adminId, AuditTrail.UpdateAiKnowledge, Table, before, Audit(entry));
            await _context.SaveChangesAsync();
            return Res<AiKnowledgeEntryResponse?>(200, "Đã lưu, trợ lý áp dụng từ câu hỏi kế tiếp", ToResponse(entry, await _context.AiPromptLogs.CountAsync(l => l.AnswerEntryId == id)));
        }

        public async Task<ApiResponse<object?>> DeleteEntryAsync(Guid adminId, Guid id)
        {
            var entry = await _context.AiKnowledgeEntries.FirstOrDefaultAsync(e => e.Id == id && !e.IsDeleted);
            if (entry == null) return Res<object?>(404, "Không tìm thấy nội dung");
            if (entry.Kind == AiKnowledgeEntry.Greeting) return Res<object?>(400, "Không xóa được lời chào, hãy tắt nếu không muốn dùng");
            entry.IsDeleted = true;
            entry.UpdatedAt = DateTimeOffset.UtcNow;
            AuditTrail.Add(_context, adminId, AuditTrail.DeleteAiKnowledge, Table, Audit(entry), null);
            await _context.SaveChangesAsync();
            return Res<object?>(200, "Đã xóa, trợ lý không dùng nội dung này nữa");
        }

        public ApiResponse<List<AiPlaceholderResponse>> GetPlaceholders() => Res(200, "Success",
            AiKnowledge.Placeholders().Select(p => new AiPlaceholderResponse { Name = p.Name, Label = p.Label, Unit = p.Unit, Value = p.Value }).ToList());

        // ================= Câu hỏi cần xem lại =================

        /// <summary>Tin trả lời báo thiếu thông tin hoặc bị chê; người dùng đã xóa cuộc trò chuyện thì không hiện nữa</summary>
        private IQueryable<AiPromptLog> NeedReview => _context.AiPromptLogs.Where(l => l.Sender == "BOT" && !l.IsDeleted && !l.Session.IsDeleted
            && (l.IsUnanswered || l.Feedback == AiPromptLog.Dislike));

        public async Task<ApiResponse<PagedResponse<AiQuestionResponse>?>> GetQuestionsAsync(string? type, bool reviewed, int page = 1, int pageSize = 20)
        {
            page = Math.Max(1, page);
            pageSize = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            type = string.IsNullOrWhiteSpace(type) ? null : type.Trim().ToUpperInvariant();
            if (type is not (null or "UNANSWERED" or "DISLIKED")) return Res<PagedResponse<AiQuestionResponse>?>(400, "type chỉ nhận: UNANSWERED, DISLIKED");

            var query = NeedReview.AsNoTracking().Where(l => (l.ReviewedAt != null) == reviewed
                && (type == null || (type == "UNANSWERED" ? l.IsUnanswered : l.Feedback == AiPromptLog.Dislike)));
            var total = await query.CountAsync();
            var items = await query.OrderByDescending(l => l.CreatedAt).ThenBy(l => l.Id).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(l => new AiQuestionResponse
                {
                    MessageId = l.Id, Answer = l.Message, IsUnanswered = l.IsUnanswered, Feedback = l.Feedback, ReviewedAt = l.ReviewedAt, CreatedAt = l.CreatedAt,
                    Question = _context.AiPromptLogs.Where(u => u.SessionId == l.SessionId && u.Sender == "USER" && u.CreatedAt < l.CreatedAt)
                        .OrderByDescending(u => u.CreatedAt).Select(u => u.Message).FirstOrDefault() ?? ""
                }).ToListAsync();
            foreach (var i in items) i.Question = AiAssistantService.StripContacts(i.Question);
            return Res<PagedResponse<AiQuestionResponse>?>(200, total == 0 ? "Không có câu hỏi nào" : "Success",
                new() { Page = page, PageSize = pageSize, TotalItems = total, Items = items });
        }

        public async Task<ApiResponse<object?>> ReviewQuestionAsync(Guid messageId, bool reviewed)
        {
            var log = await NeedReview.FirstOrDefaultAsync(l => l.Id == messageId);
            if (log == null) return Res<object?>(404, "Không tìm thấy câu hỏi");
            log.ReviewedAt = reviewed ? log.ReviewedAt ?? DateTimeOffset.UtcNow : null;
            await _context.SaveChangesAsync();
            return Res<object?>(200, reviewed ? "Đã đánh dấu xử lý xong" : "Đã đưa lại vào danh sách cần xem");
        }

        public async Task<ApiResponse<AiStatsResponse?>> GetStatsAsync(DateTime? from, DateTime? to)
        {
            var last = (to ?? VietnamTime.Today).Date;
            var first = (from ?? last.AddDays(-29)).Date;
            if (first > last) return Res<AiStatsResponse?>(400, "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc");
            if ((last - first).TotalDays >= MaxStatDays) return Res<AiStatsResponse?>(400, $"Chỉ thống kê được tối đa {MaxStatDays} ngày");
            DateTimeOffset start = VietnamTime.StartOfDayUtc(first), end = VietnamTime.StartOfDayUtc(last.AddDays(1));

            // Mỗi câu hỏi có đúng 1 tin trả lời nên đếm theo tin trả lời
            var bot = _context.AiPromptLogs.AsNoTracking().Where(l => l.Sender == "BOT" && l.CreatedAt >= start && l.CreatedAt < end);
            var sum = await bot.GroupBy(l => 1).Select(g => new
            {
                Questions = g.Count(), FixedAnswers = g.Count(l => l.AnswerEntryId != null), Unanswered = g.Count(l => l.IsUnanswered),
                Likes = g.Count(l => l.Feedback == AiPromptLog.Like), Dislikes = g.Count(l => l.Feedback == AiPromptLog.Dislike)
            }).FirstOrDefaultAsync();
            var intents = await _context.Database.SqlQuery<AiIntentCountResponse>($@"
                SELECT COALESCE(""IntentExtracted""->'intent'->>'intent', 'OTHER') AS ""Intent"", COUNT(*)::int AS ""Count""
                FROM ""AiPromptLogs"" WHERE ""Sender"" = 'BOT' AND ""CreatedAt"" >= {start} AND ""CreatedAt"" < {end} GROUP BY 1").ToListAsync();
            return Res<AiStatsResponse?>(200, "Success", new AiStatsResponse
            {
                From = first.ToString("yyyy-MM-dd"), To = last.ToString("yyyy-MM-dd"),
                Questions = sum?.Questions ?? 0, FixedAnswers = sum?.FixedAnswers ?? 0, Unanswered = sum?.Unanswered ?? 0, Likes = sum?.Likes ?? 0, Dislikes = sum?.Dislikes ?? 0,
                Users = await bot.Select(l => l.Session.UserId).Distinct().CountAsync(),
                PendingReview = await NeedReview.CountAsync(l => l.ReviewedAt == null),
                Intents = intents.OrderByDescending(i => i.Count).ToList()
            });
        }
    }
}
