using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Elo khởi đầu và kiểm soát khai gian trình độ:
    /// - Khảo sát toàn diện mỗi môn quy ra Elo 1000 - 1600 (tối đa 1400 nếu chưa có bằng chứng được duyệt), làm lại sau 90 ngày,
    ///   không làm lại khi đã có trận giải tính Elo hoặc bị Admin khóa.
    /// - Người cùng chơi đánh giá trình độ thật: từ 3 người khác nhau cùng nói lệch 1 phía thì điều chỉnh ±50 Elo 1 lần và gắn cờ.
    /// - Admin duyệt bằng chứng, xem hồ sơ bị gắn cờ, phạt khai gian (đặt lại Elo, trừ 20 Fair Play, khóa khảo sát)
    /// </summary>
    public partial class SkillRatingService : ISkillRatingService
    {
        public const string EvidenceNone = "NONE";
        public const string EvidencePending = "PENDING";
        public const string EvidenceApproved = "APPROVED";
        public const string EvidenceRejected = "REJECTED";
        public const string VerdictLower = "LOWER";
        public const string VerdictAccurate = "ACCURATE";
        public const string VerdictHigher = "HIGHER";

        public static int FeedbackThreshold => RuntimeSettings.Int(SettingKeys.SkillFeedbackThreshold);
        public static int FeedbackAdjustment => RuntimeSettings.Int(SettingKeys.SkillFeedbackAdjustment);
        public static decimal MinReviewerFairPlay => RuntimeSettings.Get(SettingKeys.SkillFeedbackMinReviewerFairPlay);
        public static decimal MisrepresentationPenalty => -RuntimeSettings.Get(SettingKeys.FairPlaySkillMisrepresentationPenalty);
        public static TimeSpan FeedbackWindow => RuntimeSettings.Hours(SettingKeys.SkillFeedbackHours);

        private readonly ApplicationDbContext _context;
        private readonly INotificationService? _notificationService;
        public SkillRatingService(ApplicationDbContext context, INotificationService? notificationService = null)
        {
            _context = context;
            _notificationService = notificationService;
        }

        public const string PenalizeAction = "PENALIZE_SKILL";
        public const string RevokePenaltyAction = "REVOKE_SKILL_PENALTY";
        public const string ReviewEvidenceAction = "REVIEW_SKILL_EVIDENCE";
        private static readonly string[] EvidenceStatuses = { EvidenceNone, EvidencePending, EvidenceApproved, EvidenceRejected, "ALL" };

        /// <summary>Báo người chơi về Elo / khảo sát của 1 môn; lỗi gửi không làm hỏng thao tác</summary>
        private async Task NotifyRatingAsync(Guid userId, Guid sportCategoryId, string title, string body)
        {
            if (_notificationService == null) return;
            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, title, body,
                    Repositories.Enums.NotificationTypes.System, Repositories.Enums.NotificationReferenceTypes.SportRating, sportCategoryId);
            }
            catch { /* Thông báo là phụ */ }
        }

        private Task<string> SportNameAsync(Guid sportCategoryId) =>
            _context.SportCategories.AsNoTracking().Where(c => c.Id == sportCategoryId).Select(c => c.Name).FirstOrDefaultAsync()!;

        private static ApiResponse<T> Res<T>(int status, string message, T data = default!) => new() { StatusCode = status, Message = message, Data = data };

        // =========================================================================
        // KHẢO SÁT TOÀN DIỆN
        // =========================================================================

        public async Task<ApiResponse<AssessmentFormResponse?>> GetFormAsync(Guid userId, Guid sportCategoryId)
        {
            var sport = await _context.SportCategories.AsNoTracking().Where(c => c.Id == sportCategoryId && !c.IsDeleted)
                .Select(c => new { c.Name, c.ScoringRule }).FirstOrDefaultAsync();
            if (sport == null) return Res<AssessmentFormResponse?>(404, "Môn thể thao không tồn tại.", null);
            var rule = SportScoringRules.EffectiveRule(sport.ScoringRule, sport.Name);

            var form = new AssessmentFormResponse { SportCategoryId = sportCategoryId, SportName = sport.Name };
            form.Questions.AddRange((await LoadFormAsync(rule)).Select(q => q.IsScale
                ? new AssessmentQuestionResponse
                {
                    Code = q.Code, Question = $"Tự chấm kỹ thuật: {q.Text}", Type = SkillAssessmentRules.ScaleType,
                    Options = Enumerable.Range(1, 5).Select(i => new AssessmentOptionResponse { Value = i.ToString(), Label = i.ToString() }).ToList()
                }
                : new AssessmentQuestionResponse
                {
                    Code = q.Code, Question = q.Text, Type = SkillAssessmentRules.SingleChoiceType,
                    Options = q.Options.Select(o => new AssessmentOptionResponse { Value = o.Value, Label = o.Label }).ToList()
                }));
            var latest = await LatestAsync(userId, sportCategoryId);
            form.Current = latest == null ? null : ToResponse(latest, sport.Name, null, await LoadFormAsync(rule));
            form.BlockedReason = await RetakeBlockReasonAsync(userId, sportCategoryId, latest);
            return Res<AssessmentFormResponse?>(200, "Success", form);
        }

        /// <param name="history">true = mọi lần làm (lịch sử); false = lần gần nhất mỗi môn</param>
        public async Task<ApiResponse<List<SkillAssessmentResponse>>> GetMyAssessmentsAsync(Guid userId, bool history = false, Guid? sportCategoryId = null)
        {
            var rows = await _context.SkillAssessments.AsNoTracking().Include(a => a.SportCategory)
                .Where(a => a.UserId == userId && !a.IsDeleted && (sportCategoryId == null || a.SportCategoryId == sportCategoryId))
                .OrderByDescending(a => a.CreatedAt).ToListAsync();
            if (!history) rows = rows.GroupBy(a => a.SportCategoryId).Select(g => g.First()).ToList();
            // Bài làm cũ chưa lưu chi tiết: suy ra câu hỏi / đáp án theo bộ câu hỏi hiện tại của môn
            var forms = new Dictionary<string, List<SkillAssessmentRules.FormQuestion>>();
            var data = new List<SkillAssessmentResponse>();
            foreach (var a in rows)
            {
                var rule = SportScoringRules.EffectiveRule(a.SportCategory.ScoringRule, a.SportCategory.Name);
                if (!forms.TryGetValue(rule, out var form)) forms[rule] = form = await LoadFormAsync(rule);
                data.Add(ToResponse(a, a.SportCategory.Name, null, form));
            }
            return Res(200, data.Count == 0 ? "Bạn chưa làm khảo sát toàn diện môn nào" : "Success", data);
        }

        public async Task<ApiResponse<SkillAssessmentResponse?>> SubmitAsync(Guid userId, Guid sportCategoryId, SubmitSkillAssessmentRequest request)
        {
            var sport = await _context.SportCategories.AsNoTracking().Where(c => c.Id == sportCategoryId && !c.IsDeleted)
                .Select(c => new { c.Name, c.ScoringRule }).FirstOrDefaultAsync();
            if (sport == null) return Res<SkillAssessmentResponse?>(404, "Môn thể thao không tồn tại.", null);
            if (await OnboardingRules.IsMissingAsync(_context, userId)) return Res<SkillAssessmentResponse?>(403, OnboardingRules.NotCompletedMessage, null).WithError(ErrorCodes.OnboardingRequired);

            var latest = await LatestAsync(userId, sportCategoryId);
            var blocked = await RetakeBlockReasonAsync(userId, sportCategoryId, latest);
            if (blocked != null) return Res<SkillAssessmentResponse?>(400, blocked, null);

            var rule = SportScoringRules.EffectiveRule(sport.ScoringRule, sport.Name);
            var answers = request?.Answers == null ? null : new Dictionary<string, string>(request.Answers, StringComparer.OrdinalIgnoreCase);
            var techniques = request?.Techniques == null ? null : new Dictionary<string, int>(request.Techniques, StringComparer.OrdinalIgnoreCase);
            var formQuestions = await LoadFormAsync(rule);
            var error = SkillAssessmentRules.Validate(answers, techniques, formQuestions);
            if (error != null) return Res<SkillAssessmentResponse?>(400, error, null);

            var evidence = (request!.EvidenceUrls ?? new()).Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList();
            if (evidence.Count > SkillAssessmentRules.MaxEvidence) return Res<SkillAssessmentResponse?>(400, $"Tối đa {SkillAssessmentRules.MaxEvidence} ảnh bằng chứng.", null);
            if (evidence.Any(u => u.Length > 500 || !Uri.TryCreate(u, UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http")))
                return Res<SkillAssessmentResponse?>(400, "Link bằng chứng không hợp lệ.", null);

            var result = SkillAssessmentRules.Score(answers!, techniques!, formQuestions);
            bool overCap = result.ComputedRating > EloRules.UnverifiedCap;
            var assessment = new SkillAssessment
            {
                Id = Guid.NewGuid(), UserId = userId, SportCategoryId = sportCategoryId,
                AnswersJson = JsonSerializer.Serialize(new { Answers = answers, Techniques = techniques, Details = BuildDetails(answers!, techniques!, formQuestions, true) }),
                Score = result.Score, ComputedRating = result.ComputedRating,
                AssignedRating = Math.Min(result.ComputedRating, EloRules.UnverifiedCap),
                Flags = result.Flags.Count == 0 ? null : string.Join(";", result.Flags),
                EvidenceUrls = evidence.Count == 0 ? null : JsonSerializer.Serialize(evidence),
                EvidenceStatus = overCap && evidence.Count > 0 ? EvidencePending : EvidenceNone,
                FormVersion = await FormVersionAsync()
            };
            _context.SkillAssessments.Add(assessment);

            var rating = await SportRatingHelper.FindAsync(_context, EloRules.OwnerUser, userId, sportCategoryId, EloRules.Personal);
            if (rating == null)
            {
                rating = new SportRating { Id = Guid.NewGuid(), OwnerType = EloRules.OwnerUser, OwnerId = userId, SportCategoryId = sportCategoryId, RatingType = EloRules.Personal, Rating = assessment.AssignedRating };
                _context.SportRatings.Add(rating);
            }
            else SportRatingHelper.Adjust(_context, rating, assessment.AssignedRating, EloRules.SourceAssessment, "Làm lại khảo sát toàn diện");
            if (result.Flags.Count > 0) SportRatingHelper.Flag(rating, "Khảo sát có câu trả lời mâu thuẫn: " + string.Join("; ", result.Flags));
            await SyncSkillLevelAsync(userId, sportCategoryId, assessment.AssignedRating);
            await _context.SaveChangesAsync();

            string message = $"Đã ghi nhận khảo sát. Elo khởi đầu của bạn: {assessment.AssignedRating} ({EloRules.Rank(assessment.AssignedRating)}).";
            if (overCap && evidence.Count > 0) message += $" Điểm khảo sát tương ứng {result.ComputedRating}: Admin duyệt bằng chứng xong sẽ cập nhật.";
            else if (overCap) message += $" Điểm khảo sát tương ứng {result.ComputedRating}, cần gửi bằng chứng thành tích để được Elo khởi đầu trên {EloRules.UnverifiedCap}.";
            if (result.Flags.Count > 0) message += " Một số câu trả lời mâu thuẫn nên đã bị trừ điểm.";
            if (EloRules.ProvisionalMatches > 0) message += $" Elo còn tạm tính trong {EloRules.ProvisionalMatches} trận giải đầu nên thay đổi nhanh hơn bình thường.";
            return Res<SkillAssessmentResponse?>(201, message, ToResponse(assessment, sport.Name, null));
        }

        /// <summary>Lý do không làm (lại) khảo sát được; null = được làm</summary>
        private async Task<string?> RetakeBlockReasonAsync(Guid userId, Guid sportId, SkillAssessment? latest)
        {
            var rating = await _context.SportRatings.AsNoTracking()
                .Where(r => r.OwnerType == EloRules.OwnerUser && r.OwnerId == userId && r.SportCategoryId == sportId && r.RatingType == EloRules.Personal)
                .Select(r => new { r.RatedMatches, r.IsAssessmentLocked }).FirstOrDefaultAsync();
            if (rating?.IsAssessmentLocked == true) return "Khảo sát môn này đã bị khóa do khai sai trình độ.";
            if (rating?.RatedMatches > 0) return "Bạn đã có trận giải tính Elo, Elo giờ chỉ thay đổi theo kết quả thi đấu.";
            if (latest == null) return null;
            if (latest.EvidenceStatus == EvidencePending) return "Bằng chứng thành tích đang chờ Admin duyệt.";
            var next = latest.CreatedAt.AddDays(SkillAssessmentRules.RetakeDays);
            if (next > DateTimeOffset.UtcNow) return $"Mỗi môn chỉ làm lại khảo sát sau {SkillAssessmentRules.RetakeDays} ngày (từ {VietnamTime.ToVietnam(next):dd/MM/yyyy}).";
            return null;
        }

        /// <summary>Trình độ trong hồ sơ môn (dùng gợi ý kèo) đồng bộ theo Elo</summary>
        private async Task SyncSkillLevelAsync(Guid userId, Guid sportId, int rating)
        {
            var level = EloRules.LevelOf(rating);
            var profile = await _context.UserSportProfiles.FirstOrDefaultAsync(p => p.UserId == userId && p.SportCategoryId == sportId && !p.IsDeleted);
            if (profile == null)
                _context.UserSportProfiles.Add(new UserSportProfile { Id = Guid.NewGuid(), UserId = userId, SportCategoryId = sportId, SkillLevel = level });
            else { profile.SkillLevel = level; profile.UpdatedAt = DateTimeOffset.UtcNow; }
        }

        private Task<SkillAssessment?> LatestAsync(Guid userId, Guid sportId) =>
            _context.SkillAssessments.AsNoTracking().Where(a => a.UserId == userId && a.SportCategoryId == sportId && !a.IsDeleted)
                .OrderByDescending(a => a.CreatedAt).FirstOrDefaultAsync();

        private static SkillAssessmentResponse ToResponse(SkillAssessment a, string? sportName, string? fullName, IReadOnlyList<SkillAssessmentRules.FormQuestion>? fallbackForm = null) => new()
        {
            Id = a.Id, UserId = a.UserId, FullName = fullName, SportCategoryId = a.SportCategoryId, SportName = sportName,
            Score = a.Score, ComputedRating = a.ComputedRating, AssignedRating = a.AssignedRating, SkillLevel = EloRules.LevelOf(a.AssignedRating),
            Flags = string.IsNullOrEmpty(a.Flags) ? new() : a.Flags.Split(';').ToList(),
            EvidenceUrls = string.IsNullOrEmpty(a.EvidenceUrls) ? new() : JsonSerializer.Deserialize<List<string>>(a.EvidenceUrls) ?? new(),
            EvidenceStatus = a.EvidenceStatus, ReviewNote = a.ReviewNote, CreatedAt = a.CreatedAt, FormVersion = a.FormVersion,
            Answers = ReadDetails(a.AnswersJson, fallbackForm)
        };

        private sealed class StoredAnswers
        {
            public Dictionary<string, string>? Answers { get; set; }
            public Dictionary<string, int>? Techniques { get; set; }
            public List<AssessmentAnswerDetailResponse>? Details { get; set; }
        }

        /// <summary>Chi tiết từng câu theo bộ câu hỏi: đáp án đã chọn và điểm gốc của câu</summary>
        private static List<AssessmentAnswerDetailResponse> BuildDetails(IDictionary<string, string> answers, IDictionary<string, int> techniques,
            IReadOnlyList<SkillAssessmentRules.FormQuestion> form, bool snapshot) =>
            form.Select(q =>
            {
                if (q.IsScale)
                {
                    int? s = techniques.TryGetValue(q.Code, out var v) ? v : null;
                    return new AssessmentAnswerDetailResponse
                    {
                        Code = q.Code, Question = $"Tự chấm kỹ thuật: {q.Text}", Type = SkillAssessmentRules.ScaleType, Value = s?.ToString(),
                        Answer = s == null ? null : $"{s}/5", Points = s == null ? null : Math.Round((s.Value - 1) / 4.0 * q.MaxPoints, 1),
                        MaxPoints = q.MaxPoints, IsSnapshot = snapshot
                    };
                }
                var value = answers.TryGetValue(q.Code, out var raw) ? raw?.Trim().ToUpperInvariant() : null;
                var option = q.Options.FirstOrDefault(o => o.Value == value);
                return new AssessmentAnswerDetailResponse
                {
                    Code = q.Code, Question = q.Text, Type = SkillAssessmentRules.SingleChoiceType, Value = value,
                    Answer = option?.Label ?? value, Points = option?.Points, MaxPoints = q.Max, IsSnapshot = snapshot
                };
            }).Where(d => d.Value != null).ToList();

        private static List<AssessmentAnswerDetailResponse> ReadDetails(string? json, IReadOnlyList<SkillAssessmentRules.FormQuestion>? fallbackForm)
        {
            if (string.IsNullOrWhiteSpace(json)) return new();
            StoredAnswers? stored;
            try { stored = JsonSerializer.Deserialize<StoredAnswers>(json); } catch (JsonException) { return new(); }
            if (stored == null) return new();
            if (stored.Details is { Count: > 0 }) return stored.Details;
            var answers = new Dictionary<string, string>(stored.Answers ?? new(), StringComparer.OrdinalIgnoreCase);
            var techniques = new Dictionary<string, int>(stored.Techniques ?? new(), StringComparer.OrdinalIgnoreCase);
            if (fallbackForm != null) return BuildDetails(answers, techniques, fallbackForm, false);
            // Không có bộ câu hỏi: trả mã câu và giá trị đã chọn
            return answers.Select(p => new AssessmentAnswerDetailResponse { Code = p.Key, Type = SkillAssessmentRules.SingleChoiceType, Value = p.Value, Answer = p.Value })
                .Concat(techniques.Select(p => new AssessmentAnswerDetailResponse { Code = p.Key, Type = SkillAssessmentRules.ScaleType, Value = p.Value.ToString(), Answer = $"{p.Value}/5" }))
                .ToList();
        }

        // =========================================================================
        // ĐÁNH GIÁ TRÌNH ĐỘ SAU TRẬN
        // =========================================================================

        public async Task<ApiResponse<object?>> SubmitFeedbackAsync(Guid reviewerId, SkillFeedbackRequest request)
        {
            var verdict = request?.Verdict?.Trim().ToUpperInvariant();
            if (verdict is not (VerdictLower or VerdictAccurate or VerdictHigher)) return Res<object?>(400, "Đánh giá chỉ nhận: LOWER, ACCURATE, HIGHER.", null);
            if (reviewerId == request!.RevieweeId) return Res<object?>(400, "Không thể tự đánh giá bản thân.", null);

            var reviewerScore = await _context.Accounts.AsNoTracking().Where(a => a.Id == reviewerId).Select(a => (decimal?)a.FairPlayScore).FirstOrDefaultAsync();
            if (reviewerScore == null) return Res<object?>(404, "Không tìm thấy tài khoản.", null);
            if (reviewerScore < MinReviewerFairPlay) return Res<object?>(403, $"Điểm Fair Play dưới {MinReviewerFairPlay:0} nên đánh giá trình độ của bạn không được ghi nhận.", null);

            var (sportId, ctxError) = await ResolveFeedbackContextAsync(reviewerId, request.RevieweeId, request.ContextId);
            if (ctxError != null) return Res<object?>(ctxError.Value.Status, ctxError.Value.Message, null);

            if (await _context.SkillFeedbacks.AnyAsync(f => f.ReviewerId == reviewerId && f.RevieweeId == request.RevieweeId && f.ContextId == request.ContextId))
                return Res<object?>(409, "Bạn đã đánh giá trình độ người này trong trận này rồi.", null);
            var rating = await SportRatingHelper.FindAsync(_context, EloRules.OwnerUser, request.RevieweeId, sportId, EloRules.Personal);
            if (rating == null) return Res<object?>(400, "Người chơi này chưa có Elo môn này.", null);

            _context.SkillFeedbacks.Add(new SkillFeedback
            {
                Id = Guid.NewGuid(), ReviewerId = reviewerId, RevieweeId = request.RevieweeId, SportCategoryId = sportId, ContextId = request.ContextId, Verdict = verdict
            });
            await _context.SaveChangesAsync();
            await ApplyFeedbackAsync(rating);
            return Res<object?>(201, "Cảm ơn bạn đã đánh giá trình độ.", null);
        }

        /// <summary>Môn của trận và kiểm tra 2 người cùng chơi (kèo / đơn: cùng check-in; trận giải: 2 bên của trận đã có kết quả)</summary>
        private async Task<(Guid SportId, (int Status, string Message)? Error)> ResolveFeedbackContextAsync(Guid reviewerId, Guid revieweeId, Guid contextId)
        {
            var now = DateTimeOffset.UtcNow;
            var match = await _context.BracketMatches.AsNoTracking().Where(m => m.Id == contextId && !m.IsDeleted)
                .Select(m => new { m.Status, m.FinishedAt, m.Tournament.CategoryId, m.Participant1Id, m.Participant2Id }).FirstOrDefaultAsync();
            if (match != null)
            {
                if (match.Status != "FINISHED") return (Guid.Empty, (400, "Trận chưa có kết quả, chưa thể đánh giá."));
                if (match.FinishedAt.HasValue && now > match.FinishedAt.Value + FeedbackWindow) return (Guid.Empty, (400, "Đã hết hạn đánh giá trình độ cho trận này."));
                var participantIds = new[] { match.Participant1Id, match.Participant2Id }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
                var players = await _context.TournamentParticipants.AsNoTracking().Where(p => participantIds.Contains(p.Id))
                    .Select(p => new { p.UserId, p.TeamId }).ToListAsync();
                var teamIds = players.Where(p => p.TeamId.HasValue).Select(p => p.TeamId!.Value).ToList();
                var ids = players.Where(p => p.UserId.HasValue).Select(p => p.UserId!.Value)
                    .Concat(await _context.TeamMembers.AsNoTracking().Where(m => teamIds.Contains(m.TeamId) && !m.IsDeleted).Select(m => m.AccountId).ToListAsync())
                    .ToHashSet();
                if (!ids.Contains(reviewerId) || !ids.Contains(revieweeId)) return (Guid.Empty, (403, "Chỉ người thi đấu trong trận mới được đánh giá trình độ nhau."));
                return (match.CategoryId, null);
            }

            var ctx = await FairPlayService.GetContextAsync(_context, contextId);
            if (ctx == null) return (Guid.Empty, (404, "Không tìm thấy trận đấu."));
            if (!ctx.Value.CheckedIn.Contains(reviewerId) || !ctx.Value.CheckedIn.Contains(revieweeId))
                return (Guid.Empty, (403, "Chỉ những người cùng check-in tại sân mới được đánh giá trình độ nhau."));
            if (now < ctx.Value.Start) return (Guid.Empty, (400, "Trận chưa bắt đầu, chưa thể đánh giá."));
            if (now > ctx.Value.End + FeedbackWindow) return (Guid.Empty, (400, "Đã hết hạn đánh giá trình độ cho trận này."));
            var sportId = ctx.Value.Type == FairPlayService.ContextLfg
                ? await _context.LfgCards.AsNoTracking().Where(c => c.Id == contextId).Select(c => c.Booking.CourtSlot.Court.CategoryId).FirstAsync()
                : await _context.Bookings.AsNoTracking().Where(b => b.Id == contextId).Select(b => b.CourtSlot.Court.CategoryId).FirstAsync();
            return (sportId, null);
        }

        /// <summary>
        /// Gộp các đánh giá chưa xét của 1 người / môn (mỗi người đánh giá tính lần gần nhất): từ 3 người cùng nói "cao hơn" và nhiều hơn
        /// tổng 2 ý còn lại thì +50 Elo; tương tự "thấp hơn" thì -50. Có điều chỉnh thì đánh dấu đã xét và gắn cờ cho Admin xem
        /// </summary>
        private async Task ApplyFeedbackAsync(SportRating rating)
        {
            var pending = await _context.SkillFeedbacks
                .Where(f => f.RevieweeId == rating.OwnerId && f.SportCategoryId == rating.SportCategoryId && f.AppliedAt == null).ToListAsync();
            var votes = pending.GroupBy(f => f.ReviewerId).Select(g => g.OrderByDescending(f => f.CreatedAt).First().Verdict).ToList();
            int higher = votes.Count(v => v == VerdictHigher), lower = votes.Count(v => v == VerdictLower), accurate = votes.Count(v => v == VerdictAccurate);

            int delta = higher >= FeedbackThreshold && higher > lower + accurate ? FeedbackAdjustment
                : lower >= FeedbackThreshold && lower > higher + accurate ? -FeedbackAdjustment : 0;
            if (delta == 0) return;

            string reason = $"{(delta > 0 ? higher : lower)} người chơi đánh giá trình độ thật {(delta > 0 ? "cao hơn" : "thấp hơn")} Elo hiện tại";
            SportRatingHelper.Adjust(_context, rating, rating.Rating + delta, EloRules.SourceFeedback, reason);
            SportRatingHelper.Flag(rating, reason + $" (đã điều chỉnh {delta:+0;-0} Elo)");
            var now = DateTimeOffset.UtcNow;
            foreach (var f in pending) f.AppliedAt = now;
            await _context.SaveChangesAsync();
            await NotifyRatingAsync(rating.OwnerId, rating.SportCategoryId, "Elo của bạn đã được điều chỉnh",
                $"Elo môn {await SportNameAsync(rating.SportCategoryId)} {(delta > 0 ? "tăng" : "giảm")} {Math.Abs(delta)} vì {reason.ToLowerInvariant()}. Elo hiện tại: {rating.Rating}.");
        }

        // =========================================================================
        // ADMIN
        // =========================================================================

        /// <param name="evidenceStatus">NONE | PENDING (mặc định) | APPROVED | REJECTED | ALL (mọi khảo sát)</param>
        public async Task<ApiResponse<List<SkillAssessmentResponse>>> GetAssessmentsAsync(string? evidenceStatus, Guid? userId = null, Guid? sportCategoryId = null, int page = 1, int pageSize = 200)
        {
            var status = string.IsNullOrWhiteSpace(evidenceStatus) ? EvidencePending : evidenceStatus.Trim().ToUpperInvariant();
            if (!EvidenceStatuses.Contains(status)) return Res(400, $"evidenceStatus chỉ nhận: {string.Join(", ", EvidenceStatuses)}", new List<SkillAssessmentResponse>());
            page = Math.Max(1, page);
            pageSize = pageSize < 1 ? 200 : Math.Min(pageSize, 200);
            bool all = status == "ALL";
            var query = _context.SkillAssessments.AsNoTracking().Include(a => a.SportCategory).Include(a => a.User)
                .Where(a => !a.IsDeleted && (all || a.EvidenceStatus == status)
                    && (userId == null || a.UserId == userId) && (sportCategoryId == null || a.SportCategoryId == sportCategoryId));
            // Chờ duyệt: cũ nhất trước; các trạng thái khác: mới nhất trước
            var rows = await (status == EvidencePending ? query.OrderBy(a => a.CreatedAt) : query.OrderByDescending(a => a.CreatedAt))
                .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            return Res(200, "Success", rows.Select(a => ToResponse(a, a.SportCategory.Name, a.User.FullName)).ToList());
        }

        public async Task<ApiResponse<SkillAssessmentResponse?>> ReviewAssessmentAsync(Guid adminId, Guid assessmentId, ReviewSkillAssessmentRequest request)
        {
            if (request?.Note?.Length > 500) return Res<SkillAssessmentResponse?>(400, "Ghi chú tối đa 500 ký tự.", null);

            await using var tx = await _context.Database.BeginTransactionAsync();
            // Khóa dòng khảo sát: 2 Admin duyệt cùng lúc không cộng Elo 2 lần
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"SkillAssessments\" WHERE \"Id\" = {assessmentId} FOR UPDATE");
            var a = await _context.SkillAssessments.Include(x => x.SportCategory).FirstOrDefaultAsync(x => x.Id == assessmentId && !x.IsDeleted);
            if (a == null) return Res<SkillAssessmentResponse?>(404, "Không tìm thấy khảo sát.", null);
            await _context.Entry(a).ReloadAsync();
            if (a.EvidenceStatus != EvidencePending) return Res<SkillAssessmentResponse?>(400, "Khảo sát này không có bằng chứng chờ duyệt.", null);

            var rating = await SportRatingHelper.FindAsync(_context, EloRules.OwnerUser, a.UserId, a.SportCategoryId, EloRules.Personal);
            if (request!.Approve && rating?.IsAssessmentLocked == true)
                return Res<SkillAssessmentResponse?>(400, "Người chơi đã bị phạt khai gian ở môn này, không thể duyệt bằng chứng để nâng Elo.", null);

            a.EvidenceStatus = request.Approve ? EvidenceApproved : EvidenceRejected;
            a.ReviewedById = adminId; a.ReviewedAt = DateTimeOffset.UtcNow; a.ReviewNote = request.Note?.Trim();
            int? before = rating?.Rating;
            if (request.Approve && rating != null)
            {
                // Đã đánh trận sau khi nộp: cộng phần chênh lệch thay vì ghi đè kết quả thi đấu
                int target = rating.RatedMatches == 0 ? a.ComputedRating : rating.Rating + (a.ComputedRating - a.AssignedRating);
                SportRatingHelper.Adjust(_context, rating, target, EloRules.SourceAdmin, "Admin duyệt bằng chứng thành tích");
                a.AssignedRating = a.ComputedRating;
                await SyncSkillLevelAsync(a.UserId, a.SportCategoryId, rating.Rating);
            }
            AuditTrail.Add(_context, adminId, ReviewEvidenceAction, "SkillAssessments", null,
                new { AssessmentId = a.Id, a.UserId, request.Approve, Note = a.ReviewNote, Before = before, After = rating?.Rating });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            string sport = a.SportCategory.Name;
            string note = string.IsNullOrEmpty(a.ReviewNote) ? "" : $" Ghi chú: {a.ReviewNote}";
            await NotifyRatingAsync(a.UserId, a.SportCategoryId,
                request.Approve ? "Bằng chứng thành tích đã được duyệt" : "Bằng chứng thành tích chưa được duyệt",
                request.Approve
                    ? $"Quản trị viên đã duyệt bằng chứng khảo sát môn {sport}." + (rating != null ? $" Elo khởi đầu: {rating.Rating}." : "") + note
                    : $"Quản trị viên chưa duyệt bằng chứng khảo sát môn {sport}, Elo khởi đầu giữ nguyên.{note}");

            string message = !request.Approve ? "Đã từ chối bằng chứng, giữ Elo khởi đầu hiện tại."
                : rating == null ? "Đã duyệt bằng chứng. Người chơi chưa có hồ sơ Elo môn này nên chưa có Elo để cập nhật."
                : "Đã duyệt bằng chứng, Elo khởi đầu được cập nhật.";
            return Res<SkillAssessmentResponse?>(200, message, ToResponse(a, sport, null));
        }

        public async Task<ApiResponse<List<FlaggedRatingResponse>>> GetFlaggedAsync(Guid? sportCategoryId = null, int page = 1, int pageSize = 200)
        {
            page = Math.Max(1, page);
            pageSize = pageSize < 1 ? 200 : Math.Min(pageSize, 200);
            var data = await _context.SportRatings.AsNoTracking().Where(r => r.IsFlagged && (sportCategoryId == null || r.SportCategoryId == sportCategoryId))
                .OrderByDescending(r => r.FlaggedAt).ThenBy(r => r.Id).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(r => new FlaggedRatingResponse
                {
                    RatingId = r.Id, OwnerType = r.OwnerType, OwnerId = r.OwnerId, SportCategoryId = r.SportCategoryId, SportName = r.SportCategory.Name,
                    OwnerName = r.OwnerType == EloRules.OwnerTeam
                        ? _context.Teams.Where(t => t.Id == r.OwnerId).Select(t => t.Name).FirstOrDefault()
                        : _context.Accounts.Where(x => x.Id == r.OwnerId).Select(x => x.FullName).FirstOrDefault(),
                    Rating = r.Rating, RatedMatches = r.RatedMatches, FlagReason = r.FlagReason, FlaggedAt = r.FlaggedAt
                }).ToListAsync();
            return Res(200, data.Count == 0 ? "Không có hồ sơ Elo nào bị gắn cờ" : "Success", data);
        }

        public async Task<ApiResponse<object?>> ClearFlagAsync(Guid adminId, Guid ratingId, ClearRatingFlagRequest? request)
        {
            var r = await _context.SportRatings.FirstOrDefaultAsync(x => x.Id == ratingId);
            if (r == null) return Res<object?>(404, "Không tìm thấy hồ sơ Elo.", null);
            if (!r.IsFlagged) return Res<object?>(400, "Hồ sơ Elo này không bị gắn cờ.", null);
            Audit(adminId, "CLEAR_RATING_FLAG", new { RatingId = r.Id, r.FlagReason, Note = request?.Note });
            r.IsFlagged = false; r.FlagReason = null; r.FlaggedAt = null;
            await _context.SaveChangesAsync();
            return Res<object?>(200, "Đã bỏ cờ, xác nhận trình độ hợp lệ.", null);
        }

        public async Task<ApiResponse<object?>> PenalizeAsync(Guid adminId, Guid ratingId, PenalizeSkillRequest request)
        {
            var r = await _context.SportRatings.FirstOrDefaultAsync(x => x.Id == ratingId);
            if (r == null) return Res<object?>(404, "Không tìm thấy hồ sơ Elo.", null);
            if (r.OwnerType != EloRules.OwnerUser) return Res<object?>(400, "Chỉ phạt khai gian trên Elo cá nhân.", null);
            if (string.IsNullOrWhiteSpace(request?.Reason) || request.Reason.Trim().Length > 500) return Res<object?>(400, "Vui lòng nhập lý do (tối đa 500 ký tự).", null);
            if (request.NewRating < EloRules.Floor || request.NewRating > EloRules.MaxRating) return Res<object?>(400, $"Elo mới phải từ {EloRules.Floor} đến {EloRules.MaxRating}.", null);
            if (r.IsAssessmentLocked) return Res<object?>(400, "Người chơi đã bị phạt khai gian ở môn này.", null);

            var reason = "Khai gian trình độ: " + request.Reason.Trim();
            int before = r.Rating;
            if (request.NewRating.HasValue && request.NewRating != r.Rating) SportRatingHelper.Adjust(_context, r, request.NewRating.Value, EloRules.SourceAdmin, reason);
            r.IsAssessmentLocked = true;
            r.IsFlagged = false; r.FlagReason = null; r.FlaggedAt = null;
            var applied = await FairPlayRules.ApplyAsync(_context, r.OwnerId, MisrepresentationPenalty, FairPlayRules.SourceAdmin, reason, request.ReportId ?? r.Id, adminId);
            await SyncSkillLevelAsync(r.OwnerId, r.SportCategoryId, r.Rating);
            Audit(adminId, PenalizeAction, new { RatingId = r.Id, UserId = r.OwnerId, Before = before, After = r.Rating, request.ReportId, Reason = reason, FairPlayApplied = applied });
            await _context.SaveChangesAsync();
            await NotifyRatingAsync(r.OwnerId, r.SportCategoryId, "Bạn bị phạt khai sai trình độ",
                $"Quản trị viên xác nhận bạn khai sai trình độ môn {await SportNameAsync(r.SportCategoryId)}. Lý do: {request.Reason.Trim()}. "
                + (before != r.Rating ? $"Elo {before} → {r.Rating}, " : "") + $"trừ {Math.Abs(applied):0.##} điểm Fair Play, khảo sát môn này bị khóa.");
            return Res<object?>(200, $"Đã phạt khai gian: Elo {before} → {r.Rating}, trừ {Math.Abs(applied):0.##} điểm Fair Play, khóa khảo sát môn này.", null);
        }

        /// <summary>
        /// Gỡ phạt khai gian (phạt nhầm): mở lại khảo sát môn đó, cộng lại điểm Fair Play đã trừ,
        /// restoreRating = true thì trả Elo về mức trước khi phạt (lấy từ nhật ký lần phạt gần nhất)
        /// </summary>
        public async Task<ApiResponse<object?>> RevokePenaltyAsync(Guid adminId, Guid ratingId, RevokeSkillPenaltyRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Reason) || request.Reason.Trim().Length > 500) return Res<object?>(400, "Vui lòng nhập lý do (tối đa 500 ký tự).", null);
            var r = await _context.SportRatings.FirstOrDefaultAsync(x => x.Id == ratingId);
            if (r == null) return Res<object?>(404, "Không tìm thấy hồ sơ Elo.", null);
            if (!r.IsAssessmentLocked) return Res<object?>(400, "Hồ sơ Elo này không bị phạt khai gian.", null);

            // Lần phạt gần nhất của hồ sơ này: Elo trước khi phạt và số điểm Fair Play đã trừ
            var key = JsonSerializer.Serialize(new { RatingId = r.Id });
            var log = await _context.AuditLogs.AsNoTracking()
                .Where(l => l.Action == PenalizeAction && l.NewValues != null && EF.Functions.JsonContains(l.NewValues, key))
                .OrderByDescending(l => l.CreatedAt).Select(l => l.NewValues).FirstOrDefaultAsync();
            int? before = null; decimal fairPlayBack = -MisrepresentationPenalty;
            if (log != null)
            {
                using var doc = JsonDocument.Parse(log);
                if (doc.RootElement.TryGetProperty("Before", out var b) && b.TryGetInt32(out var bv)) before = bv;
                if (doc.RootElement.TryGetProperty("FairPlayApplied", out var fp) && fp.TryGetDecimal(out var fpv)) fairPlayBack = Math.Abs(fpv);
            }

            var reason = "Gỡ phạt khai gian: " + request.Reason.Trim();
            int current = r.Rating;
            if (request.RestoreRating && before.HasValue && before.Value != r.Rating)
                SportRatingHelper.Adjust(_context, r, before.Value, EloRules.SourceAdmin, reason);
            r.IsAssessmentLocked = false;
            var applied = await FairPlayRules.ApplyAsync(_context, r.OwnerId, fairPlayBack, FairPlayRules.SourceAdmin, reason, r.Id, adminId);
            await SyncSkillLevelAsync(r.OwnerId, r.SportCategoryId, r.Rating);
            Audit(adminId, RevokePenaltyAction, new { RatingId = r.Id, UserId = r.OwnerId, Before = current, After = r.Rating, FairPlayRestored = applied, Reason = reason });
            await _context.SaveChangesAsync();

            await NotifyRatingAsync(r.OwnerId, r.SportCategoryId, "Đã gỡ phạt khai sai trình độ",
                $"Quản trị viên đã gỡ phạt khai sai trình độ môn {await SportNameAsync(r.SportCategoryId)}: mở lại khảo sát"
                + (r.Rating != current ? $", Elo {current} → {r.Rating}" : "") + (applied > 0 ? $", cộng lại {applied:0.##} điểm Fair Play" : "") + ".");
            return Res<object?>(200, $"Đã gỡ phạt: mở lại khảo sát" + (r.Rating != current ? $", Elo {current} → {r.Rating}" : "")
                + (applied > 0 ? $", cộng lại {applied:0.##} điểm Fair Play" : "") + ".", null);
        }

        private void Audit(Guid adminId, string action, object values) => _context.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(), UserId = adminId, Action = action, TableName = "SportRatings", NewValues = JsonSerializer.Serialize(values)
        });
    }
}
