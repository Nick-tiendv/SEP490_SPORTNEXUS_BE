using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Bộ câu hỏi khảo sát toàn diện lưu trong DB, Admin thêm / sửa / xóa. Mỗi lần sửa tăng phiên bản form;
    /// khảo sát đã làm giữ nguyên điểm và Elo (không tính lại), lần làm sau dùng bộ câu hỏi mới.
    /// </summary>
    public partial class SkillRatingService
    {
        public const string FormVersionKey = "SkillFormVersion";
        private static readonly Regex CodeRegex = new("^[A-Z0-9_]{1,50}$");

        /// <summary>Bộ câu hỏi đang dùng của 1 luật môn: câu chung + câu kỹ thuật của môn (không có thì dùng bộ GENERIC)</summary>
        private Task<List<SkillAssessmentRules.FormQuestion>> LoadFormAsync(string ruleKey) => LoadFormAsync(_context, ruleKey);

        /// <summary>Như trên, dùng chung cho seeder demo (làm khảo sát toàn diện thay người chơi demo)</summary>
        internal static async Task<List<SkillAssessmentRules.FormQuestion>> LoadFormAsync(ApplicationDbContext _context, string ruleKey)
        {
            if (!await _context.SkillQuestions.AnyAsync(q => !q.IsDeleted)) return SkillAssessmentRules.DefaultForm(ruleKey);
            var rows = await _context.SkillQuestions.AsNoTracking().Include(q => q.Options)
                .Where(q => !q.IsDeleted && q.IsActive && (q.ScoringRule == null || q.ScoringRule == ruleKey || q.ScoringRule == SkillAssessmentRules.GenericRule))
                .ToListAsync();
            bool ownTechniques = rows.Any(q => q.ScoringRule == ruleKey);
            return rows.Where(q => q.ScoringRule == null || q.ScoringRule == (ownTechniques ? ruleKey : SkillAssessmentRules.GenericRule))
                .OrderBy(q => q.ScoringRule == null ? 0 : 1).ThenBy(q => q.OrderIndex).ThenBy(q => q.Code)
                .Select(q => new SkillAssessmentRules.FormQuestion(q.Code, q.Text, q.Type, q.MaxPoints,
                    q.Options.Where(o => !o.IsDeleted).OrderBy(o => o.OrderIndex).Select(o => new SkillAssessmentRules.Option(o.Value, o.Label, o.Points)).ToList()))
                .ToList();
        }

        private async Task<int> FormVersionAsync()
        {
            var value = await _context.SystemSettings.AsNoTracking().Where(s => s.Key == FormVersionKey).Select(s => s.Value).FirstOrDefaultAsync();
            return int.TryParse(value, out var v) && v > 0 ? v : 1;
        }

        private async Task BumpFormVersionAsync(Guid adminId) =>
            await PlatformSettings.SetAsync(_context, FormVersionKey, (await FormVersionAsync() + 1).ToString(), adminId);

        public async Task<ApiResponse<SkillQuestionListResponse?>> GetQuestionsAsync(string? scoringRule)
        {
            var scope = NormalizeScope(scoringRule);
            var query = _context.SkillQuestions.AsNoTracking().Include(q => q.Options).Where(q => !q.IsDeleted);
            if (scope == "COMMON") query = query.Where(q => q.ScoringRule == null);
            else if (scope != null) query = query.Where(q => q.ScoringRule == scope);
            var rows = await query.ToListAsync();
            var data = new SkillQuestionListResponse
            {
                FormVersion = await FormVersionAsync(),
                Questions = rows.OrderBy(q => q.ScoringRule == null ? "" : q.ScoringRule).ThenBy(q => q.OrderIndex).ThenBy(q => q.Code).Select(ToQuestionResponse).ToList()
            };
            return Res<SkillQuestionListResponse?>(200, "Success", data);
        }

        public async Task<ApiResponse<SkillQuestionResponse?>> CreateQuestionAsync(Guid adminId, SkillQuestionRequest request)
        {
            var (error, scope) = await ValidateQuestionAsync(request, null);
            if (error != null) return Res<SkillQuestionResponse?>(400, error, null);
            var q = new SkillQuestion { Id = Guid.NewGuid(), ScoringRule = scope };
            Apply(q, request);
            _context.SkillQuestions.Add(q);
            await _context.SaveChangesAsync();
            await BumpFormVersionAsync(adminId);
            return Res<SkillQuestionResponse?>(201, "Đã thêm câu hỏi. Áp dụng cho các lần làm khảo sát từ bây giờ.", ToQuestionResponse(q));
        }

        public async Task<ApiResponse<SkillQuestionResponse?>> UpdateQuestionAsync(Guid adminId, Guid questionId, SkillQuestionRequest request)
        {
            var q = await _context.SkillQuestions.Include(x => x.Options).FirstOrDefaultAsync(x => x.Id == questionId && !x.IsDeleted);
            if (q == null) return Res<SkillQuestionResponse?>(404, "Không tìm thấy câu hỏi.", null);
            var (error, scope) = await ValidateQuestionAsync(request, q);
            if (error != null) return Res<SkillQuestionResponse?>(400, error, null);
            q.ScoringRule = scope;
            _context.SkillQuestionOptions.RemoveRange(q.Options);
            q.Options.Clear();
            Apply(q, request);
            q.UpdatedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            await BumpFormVersionAsync(adminId);
            return Res<SkillQuestionResponse?>(200, "Đã sửa câu hỏi. Khảo sát đã làm giữ nguyên điểm và Elo.", ToQuestionResponse(q));
        }

        public async Task<ApiResponse<object?>> DeleteQuestionAsync(Guid adminId, Guid questionId)
        {
            var q = await _context.SkillQuestions.FirstOrDefaultAsync(x => x.Id == questionId && !x.IsDeleted);
            if (q == null) return Res<object?>(404, "Không tìm thấy câu hỏi.", null);
            q.IsDeleted = true;
            q.UpdatedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            await BumpFormVersionAsync(adminId);
            return Res<object?>(200, "Đã xóa câu hỏi. Khảo sát đã làm giữ nguyên điểm và Elo.", null);
        }

        /// <summary>Phạm vi: null / "" / "COMMON" = câu chung; còn lại = luật môn (chữ hoa)</summary>
        private static string? NormalizeScope(string? scoringRule) =>
            string.IsNullOrWhiteSpace(scoringRule) ? null : scoringRule.Trim().ToUpperInvariant();

        private async Task<(string? Error, string? Scope)> ValidateQuestionAsync(SkillQuestionRequest? r, SkillQuestion? existing)
        {
            if (r == null) return ("Dữ liệu không hợp lệ.", null);
            var code = r.Code?.Trim().ToUpperInvariant() ?? "";
            if (!CodeRegex.IsMatch(code)) return ("Mã câu chỉ gồm chữ hoa, số, dấu gạch dưới (tối đa 50 ký tự).", null);
            var text = r.Text?.Trim() ?? "";
            if (text.Length == 0 || text.Length > 500) return ("Nội dung câu hỏi từ 1 đến 500 ký tự.", null);
            var type = r.Type?.Trim().ToUpperInvariant();
            if (type is not (SkillAssessmentRules.SingleChoiceType or SkillAssessmentRules.ScaleType)) return ("Loại câu chỉ nhận: SINGLE_CHOICE, SCALE_1_5.", null);
            var scope = NormalizeScope(r.ScoringRule);
            if (scope == "COMMON") scope = null;
            if (scope != null && (scope.Length > 30 || !CodeRegex.IsMatch(scope))) return ("Luật môn (scoringRule) không hợp lệ.", null);
            if (r.OrderIndex is < 0 or > 1000) return ("Thứ tự từ 0 đến 1000.", null);

            if (type == SkillAssessmentRules.ScaleType)
            {
                if (r.MaxPoints is not (>= 1 and <= 100)) return ("Câu tự chấm 1 - 5 cần điểm tối đa (maxPoints) từ 1 đến 100.", null);
            }
            else
            {
                var options = r.Options ?? new();
                if (options.Count < 2 || options.Count > 10) return ("Câu chọn 1 đáp án cần từ 2 đến 10 đáp án.", null);
                var values = new HashSet<string>();
                foreach (var o in options)
                {
                    var v = o.Value?.Trim().ToUpperInvariant() ?? "";
                    if (!CodeRegex.IsMatch(v)) return ("Giá trị đáp án chỉ gồm chữ hoa, số, dấu gạch dưới (tối đa 50 ký tự).", null);
                    if (!values.Add(v)) return ($"Giá trị đáp án \"{v}\" bị trùng.", null);
                    var label = o.Label?.Trim() ?? "";
                    if (label.Length == 0 || label.Length > 200) return ("Nội dung đáp án từ 1 đến 200 ký tự.", null);
                    if (o.Points is < 0 or > 100) return ("Điểm mỗi đáp án từ 0 đến 100.", null);
                }
            }

            bool taken = await _context.SkillQuestions.AnyAsync(q => !q.IsDeleted && q.Code == code && q.ScoringRule == scope && (existing == null || q.Id != existing.Id));
            if (taken) return ($"Mã câu \"{code}\" đã có trong {(scope == null ? "bộ câu chung" : $"bộ câu của {scope}")}.", null);
            return (null, scope);
        }

        private static void Apply(SkillQuestion q, SkillQuestionRequest r)
        {
            q.Code = r.Code!.Trim().ToUpperInvariant();
            q.Text = r.Text!.Trim();
            q.Type = r.Type!.Trim().ToUpperInvariant();
            q.OrderIndex = r.OrderIndex ?? 0;
            q.IsActive = r.IsActive ?? true;
            q.MaxPoints = q.Type == SkillAssessmentRules.ScaleType ? r.MaxPoints!.Value : 0;
            if (q.Type == SkillAssessmentRules.SingleChoiceType)
                foreach (var (o, i) in r.Options!.Select((o, i) => (o, i)))
                    q.Options.Add(new SkillQuestionOption { Id = Guid.NewGuid(), QuestionId = q.Id, Value = o.Value!.Trim().ToUpperInvariant(), Label = o.Label!.Trim(), Points = o.Points, OrderIndex = i });
        }

        private static SkillQuestionResponse ToQuestionResponse(SkillQuestion q) => new()
        {
            Id = q.Id, Code = q.Code, Text = q.Text, Type = q.Type, ScoringRule = q.ScoringRule, MaxPoints = q.MaxPoints,
            OrderIndex = q.OrderIndex, IsActive = q.IsActive, UpdatedAt = q.UpdatedAt ?? q.CreatedAt,
            Options = q.Options.Where(o => !o.IsDeleted).OrderBy(o => o.OrderIndex)
                .Select(o => new SkillQuestionOptionResponse { Value = o.Value, Label = o.Label, Points = o.Points }).ToList()
        };
    }
}
