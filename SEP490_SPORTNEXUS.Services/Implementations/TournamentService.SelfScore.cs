using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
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
    /// Tỉ số 2 bên tự xác nhận, cho trận không có trọng tài: 1 bên gửi (trận sang PENDING_CONFIRM), bên kia xác nhận / phản đối / gửi tỉ số của mình.
    /// - Xác nhận, hoặc 2 bên gửi trùng nhau: chốt kết quả như Ban tổ chức nhập điểm (ScoreMatchAsync).
    /// - Phản đối, hoặc 2 bên gửi khác nhau: Ban tổ chức nhập tỉ số để chốt (PUT /matches/{id}/score).
    /// - Quá TournamentRules.ScoreConfirmMinutes không trả lời: tự chốt; riêng trận chốt xong là không sửa được (chung kết, trận cuối vòng bảng) thì chờ Ban tổ chức
    /// </summary>
    public partial class TournamentService
    {
        private static readonly string[] OpenScoreReportStatuses = { ScoreSubmissionStatuses.Pending, ScoreSubmissionStatuses.Expired, ScoreSubmissionStatuses.Disputed };

        /// <summary>Chốt 1 tỉ số tự báo: trạng thái mới (CONFIRMED / AUTO_CONFIRMED) và người xác nhận (null = hệ thống)</summary>
        private sealed record SelfReportClose(Guid SubmissionId, string Status, Guid? ResponderId);

        private sealed record ReportedScore(List<MatchSetScoreDto> Sets, int? TiebreakP1, int? TiebreakP2);

        /// <summary>Đấu thủ / đội trưởng gửi tỉ số trận của mình. Đối thủ đã gửi đúng tỉ số đó thì chốt luôn, khác thì chuyển Ban tổ chức</summary>
        public async Task<ApiResponse<object?>> ReportScoreAsync(Guid userId, Guid matchId, UpdateMatchScoreRequest request)
        {
            var match = await LoadReportMatchAsync(matchId);
            if (match == null) return Res(404, "Trận đấu không tồn tại.");
            var side = await ReportSideAsync(match, userId);
            if (side == null) return Res(403, NotRepresentativeMessage);
            var blocked = await ReportBlockedAsync(match, userId);
            if (blocked != null) return Res(400, blocked);
            if (!string.IsNullOrWhiteSpace(request.ResultType) && !request.ResultType.Trim().Equals(MatchResultTypes.Normal, StringComparison.OrdinalIgnoreCase))
                return Res(400, "Trận có bên không ra sân hoặc bỏ cuộc do Ban tổ chức nhập kết quả.");
            var (score, error) = await CheckScoreAsync(match, request);
            if (score == null) return error!;
            var json = JsonSerializer.Serialize(new ReportedScore(score.Sets, request.TiebreakP1, request.TiebreakP2));

            MatchScoreSubmission? agreed, opposing;
            await using (var tx = await _context.Database.BeginTransactionAsync())
            {
                if (!await LockOpenMatchAsync(match)) return Res(409, MatchChangedMessage);
                var open = await _context.MatchScoreSubmissions.Where(s => s.BracketMatchId == matchId && OpenScoreReportStatuses.Contains(s.Status)).ToListAsync();
                if (open.Any(s => s.Status == ScoreSubmissionStatuses.Disputed)) return Res(400, WaitOrganizerMessage);
                opposing = open.FirstOrDefault(s => s.ParticipantId != side);
                agreed = opposing?.ScoreJson == json ? opposing : null;
                if (agreed == null)
                {
                    foreach (var old in open.Where(s => s.ParticipantId == side)) old.Status = ScoreSubmissionStatuses.Closed;
                    var now = DateTimeOffset.UtcNow;
                    _context.MatchScoreSubmissions.Add(new MatchScoreSubmission
                    {
                        Id = Guid.NewGuid(), BracketMatchId = matchId, ParticipantId = side.Value, SubmittedById = userId, ScoreJson = json, CreatedAt = now,
                        Status = opposing == null ? ScoreSubmissionStatuses.Pending : ScoreSubmissionStatuses.Disputed
                    });
                    if (opposing != null) MarkDisputed(opposing, userId, "Hai bên gửi hai tỉ số khác nhau.", now);
                    match.Status = MatchStatuses.PendingConfirm;
                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();
                }
            }
            if (agreed != null) return await CloseWithReportAsync(match, agreed, ScoreSubmissionStatuses.Confirmed, userId);
            if (opposing != null)
            {
                await NotifyDisputeAsync(match, "Hai bên gửi hai tỉ số khác nhau.");
                return Res(200, "Tỉ số bạn gửi khác tỉ số đối thủ đã gửi. " + WaitOrganizerMessage, new { matchId, status = ScoreSubmissionStatuses.Disputed });
            }

            var other = side == match.Participant1Id ? match.Participant2 : match.Participant1;
            await NotifyTournamentAsync(await RepresentativesAsync(other!), "Xác nhận tỉ số trận đấu",
                $"{match.Tournament.Name} - {match.RoundName}: đối thủ báo tỉ số {mParticipantDisplayName(match.Participant1)} {score.Outcome.Summary} {mParticipantDisplayName(match.Participant2)}. "
                + $"Hãy xác nhận hoặc phản đối trong {TournamentRules.Label(TournamentRules.ScoreConfirmMinutes)}.", match.TournamentId, matchId);
            return Res(200, "Đã gửi tỉ số, chờ đối thủ xác nhận.", new
            {
                matchId, status = ScoreSubmissionStatuses.Pending, confirmDeadline = DateTimeOffset.UtcNow.AddMinutes(TournamentRules.ScoreConfirmMinutes)
            });
        }

        /// <summary>Đấu thủ / đội trưởng xác nhận tỉ số đối thủ gửi: chốt kết quả trận</summary>
        public async Task<ApiResponse<object?>> ConfirmScoreReportAsync(Guid userId, Guid matchId)
        {
            var (match, report, error) = await ReportToAnswerAsync(userId, matchId);
            return error ?? await CloseWithReportAsync(match!, report!, ScoreSubmissionStatuses.Confirmed, userId);
        }

        /// <summary>Đấu thủ / đội trưởng phản đối tỉ số đối thủ gửi: Ban tổ chức nhập tỉ số để chốt</summary>
        public async Task<ApiResponse<object?>> DisputeScoreReportAsync(Guid userId, Guid matchId, string? reason)
        {
            reason = reason?.Trim();
            if (string.IsNullOrEmpty(reason)) return Res(400, "Vui lòng nhập lý do phản đối tỉ số.");
            if (reason.Length > 500) return Res(400, "Lý do tối đa 500 ký tự.");
            var (match, answer, error) = await ReportToAnswerAsync(userId, matchId);
            if (error != null) return error;

            await using (var tx = await _context.Database.BeginTransactionAsync())
            {
                if (!await LockOpenMatchAsync(match!)) return Res(409, MatchChangedMessage);
                var report = await _context.MatchScoreSubmissions.FirstOrDefaultAsync(s => s.Id == answer!.Id
                    && (s.Status == ScoreSubmissionStatuses.Pending || s.Status == ScoreSubmissionStatuses.Expired));
                if (report == null) return Res(409, MatchChangedMessage);
                MarkDisputed(report, userId, reason, DateTimeOffset.UtcNow);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            }
            await NotifyDisputeAsync(match!, reason);
            return Res(200, "Đã phản đối tỉ số. " + WaitOrganizerMessage, new { matchId, status = ScoreSubmissionStatuses.Disputed });
        }

        /// <summary>Job: tỉ số tự báo quá hạn mà đối thủ không trả lời. Trả về số trận đã xử lý</summary>
        public async Task<int> ProcessScoreReportsAsync(DateTimeOffset now)
        {
            var cutoff = now.AddMinutes(-TournamentRules.ScoreConfirmMinutes);
            var due = await _context.MatchScoreSubmissions.AsNoTracking()
                .Where(s => s.Status == ScoreSubmissionStatuses.Pending && s.CreatedAt <= cutoff
                    && s.BracketMatch.Tournament.Status == TournamentStatus.IN_PROGRESS && !s.BracketMatch.Tournament.IsLocked)
                .OrderBy(s => s.CreatedAt).Take(50).ToListAsync();
            int done = 0;
            foreach (var report in due)
            {
                _context.ChangeTracker.Clear();
                var match = await LoadReportMatchAsync(report.BracketMatchId);
                if (match == null) continue;
                if (await IsDecidingMatchAsync(match))
                {
                    // Chốt trận này là đóng giải / đóng vòng bảng, không sửa lại được: không tự chốt khi 1 bên im lặng
                    int expired = await _context.MatchScoreSubmissions.Where(s => s.Id == report.Id && s.Status == ScoreSubmissionStatuses.Pending)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, ScoreSubmissionStatuses.Expired));
                    if (expired == 0) continue;
                    await NotifyTournamentAsync(new[] { match.Tournament.OrganizerId }, "Trận đấu chờ Ban tổ chức chốt tỉ số",
                        $"{match.Tournament.Name} - {match.RoundName}: 1 bên đã báo tỉ số nhưng đối thủ không xác nhận. Đây là trận quyết định nên cần Ban tổ chức nhập tỉ số để chốt.", match.TournamentId, match.Id);
                    done++;
                }
                else if ((await CloseWithReportAsync(match, report, ScoreSubmissionStatuses.AutoConfirmed, null)).StatusCode == 200) done++;
            }
            return done;
        }

        #region Helpers

        private const string NotRepresentativeMessage = "Chỉ đấu thủ của trận hoặc đội trưởng mới được gửi, xác nhận hay phản đối tỉ số.";
        private const string WaitOrganizerMessage = "Hai bên không khớp tỉ số, Ban tổ chức sẽ nhập kết quả trận này.";
        private const string MatchChangedMessage = "Trận đấu vừa thay đổi. Vui lòng tải lại trận đấu.";

        private Task<BracketMatch?> LoadReportMatchAsync(Guid matchId) => _context.BracketMatches
            .Include(m => m.Tournament).Include(m => m.CourtSlot)
            .Include(m => m.Participant1!).ThenInclude(p => p.User!).Include(m => m.Participant1!).ThenInclude(p => p.Team!)
            .Include(m => m.Participant2!).ThenInclude(p => p.User!).Include(m => m.Participant2!).ThenInclude(p => p.Team!)
            .FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);

        /// <summary>Người được trả lời thay cho 1 bên: đấu thủ đơn, đội trưởng, hoặc cả 2 người của cặp ghép ngẫu nhiên (cặp này không có đội trưởng thật)</summary>
        private async Task<List<Guid>> RepresentativesAsync(TournamentParticipant side)
        {
            if (side.Team == null) return side.UserId.HasValue ? new() { side.UserId.Value } : new();
            if (!side.Team.IsAutoGenerated) return new() { side.Team.CreatedById };
            return await _context.TeamMembers.Where(m => m.TeamId == side.TeamId && !m.IsDeleted).Select(m => m.AccountId).ToListAsync();
        }

        /// <summary>Bên mà người này đại diện; null khi không phải người đại diện, hoặc đại diện cả 2 bên (không được tự xác nhận với chính mình)</summary>
        private async Task<Guid?> ReportSideAsync(BracketMatch match, Guid userId)
        {
            bool first = match.Participant1 != null && (await RepresentativesAsync(match.Participant1)).Contains(userId);
            bool second = match.Participant2 != null && (await RepresentativesAsync(match.Participant2)).Contains(userId);
            return first == second ? null : first ? match.Participant1Id : match.Participant2Id;
        }

        /// <summary>Lý do trận này chưa / không được tự báo tỉ số; null = được</summary>
        private async Task<string?> ReportBlockedAsync(BracketMatch match, Guid userId)
        {
            if (match.Participant1 == null || match.Participant2 == null) return "Trận đấu chưa xác định đủ 2 đấu thủ.";
            if (match.Status == "FINISHED") return "Trận đấu đã có kết quả.";
            if (match.Tournament.Status != TournamentStatus.IN_PROGRESS) return "Giải đấu không ở trạng thái đang thi đấu.";
            if (match.Tournament.IsLocked) return "Giải đấu đang bị Quản trị viên tạm khóa.";
            if (await _context.MatchOfficials.AnyAsync(o => o.BracketMatchId == match.Id && !o.IsDeleted && !o.Staff.IsDeleted))
                return "Trận đấu có trọng tài nên tỉ số do trọng tài hoặc Ban tổ chức nhập.";
            if (match.EffectiveStart == null || match.EffectiveStart > DateTimeOffset.UtcNow) return "Chưa tới giờ thi đấu của trận.";
            var presence = (await TournamentMatchTickets.PresenceAsync(_context, new[] { new TournamentMatchTickets.MatchSides(match.Id, match.Participant1Id, match.Participant1.TeamId,
                match.Participant2Id, match.Participant2.TeamId, SportFormatRules.MinPresent(match.Tournament.SportFormatJson)) })).GetValueOrDefault(match.Id);
            if (!presence.P1 || !presence.P2) return "Cả hai bên phải điểm danh trận này trước khi tự báo tỉ số.";
            if (!await _context.CheckInLogs.AnyAsync(c => !c.IsDeleted && c.BracketMatchId == match.Id && c.TournamentParticipant!.UserId == userId))
                return "Bạn chưa điểm danh trận này nên không gửi tỉ số được.";
            return null;
        }

        /// <summary>Tỉ số của đối thủ mà người này đang được xác nhận / phản đối</summary>
        private async Task<(BracketMatch? Match, MatchScoreSubmission? Report, ApiResponse<object?>? Error)> ReportToAnswerAsync(Guid userId, Guid matchId)
        {
            var match = await LoadReportMatchAsync(matchId);
            if (match == null) return (null, null, Res(404, "Trận đấu không tồn tại."));
            var side = await ReportSideAsync(match, userId);
            if (side == null) return (null, null, Res(403, NotRepresentativeMessage));
            if (match.Tournament.IsLocked) return (null, null, Res(403, "Giải đấu đang bị Quản trị viên tạm khóa."));
            var report = await _context.MatchScoreSubmissions.AsNoTracking().FirstOrDefaultAsync(s => s.BracketMatchId == matchId && s.ParticipantId != side
                && (s.Status == ScoreSubmissionStatuses.Pending || s.Status == ScoreSubmissionStatuses.Expired));
            return report == null ? (null, null, Res(400, "Không có tỉ số nào của đối thủ đang chờ bạn xác nhận.")) : (match, report, null);
        }

        /// <summary>Khóa dòng giải (cùng khóa với nhập điểm / hủy giải) rồi đọc lại; false = trận đã có kết quả hoặc giải không còn thi đấu</summary>
        private async Task<bool> LockOpenMatchAsync(BracketMatch match)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = {match.TournamentId} FOR UPDATE");
            await _context.Entry(match.Tournament).ReloadAsync();
            await _context.Entry(match).ReloadAsync();
            return match.Status != "FINISHED" && match.Tournament.Status == TournamentStatus.IN_PROGRESS;
        }

        private static void MarkDisputed(MatchScoreSubmission report, Guid userId, string reason, DateTimeOffset now)
        {
            report.Status = ScoreSubmissionStatuses.Disputed;
            report.RespondedById = userId;
            report.RespondedAt = now;
            report.DisputeReason = reason;
        }

        /// <summary>Ghi kết quả trận theo tỉ số tự báo, qua cùng luồng nhập điểm của Ban tổ chức (đẩy vòng sau, đóng giải, Elo, thông báo)</summary>
        private Task<ApiResponse<object?>> CloseWithReportAsync(BracketMatch match, MatchScoreSubmission report, string status, Guid? responderId)
        {
            var s = JsonSerializer.Deserialize<ReportedScore>(report.ScoreJson)!;
            return ScoreMatchAsync(match.Tournament.OrganizerId, match.Id, new UpdateMatchScoreRequest { Sets = s.Sets, TiebreakP1 = s.TiebreakP1, TiebreakP2 = s.TiebreakP2 },
                isAdmin: true, viaComplaint: false, new SelfReportClose(report.Id, status, responderId));
        }

        /// <summary>
        /// Trận sắp có kết quả (gọi trong transaction đã khóa giải): đóng mọi tỉ số tự báo còn mở. selfReport: tỉ số được chốt,
        /// trả về false khi nó không còn chờ xác nhận
        /// </summary>
        private async Task<bool> CloseScoreReportsAsync(Guid matchId, SelfReportClose? selfReport)
        {
            var open = await _context.MatchScoreSubmissions.Where(s => s.BracketMatchId == matchId && OpenScoreReportStatuses.Contains(s.Status)).ToListAsync();
            if (selfReport != null && !open.Any(s => s.Id == selfReport.SubmissionId && s.Status != ScoreSubmissionStatuses.Disputed)) return false;
            foreach (var s in open)
            {
                bool chosen = s.Id == selfReport?.SubmissionId;
                s.Status = chosen ? selfReport!.Status : ScoreSubmissionStatuses.Closed;
                if (!chosen) continue;
                s.RespondedById = selfReport!.ResponderId;
                s.RespondedAt = DateTimeOffset.UtcNow;
            }
            return true;
        }

        /// <summary>Trận chốt xong là không sửa được nữa: chung kết, hoặc trận cuối cùng của vòng bảng (đóng giải vòng tròn / sinh vòng loại trực tiếp)</summary>
        private async Task<bool> IsDecidingMatchAsync(BracketMatch match) => match.Stage == BracketStages.Group
            ? !await _context.BracketMatches.AnyAsync(m => m.TournamentId == match.TournamentId && m.Stage == BracketStages.Group && !m.IsDeleted && m.Id != match.Id && m.Status != "FINISHED")
            : match.MatchIndex == 1;

        private async Task NotifyDisputeAsync(BracketMatch match, string reason)
        {
            string where = $"{match.Tournament.Name} - {match.RoundName}";
            await NotifyTournamentAsync(new[] { match.Tournament.OrganizerId }, "Hai bên không khớp tỉ số",
                $"{where}: {mParticipantDisplayName(match.Participant1)} và {mParticipantDisplayName(match.Participant2)} không thống nhất tỉ số. Lý do: {reason} Hãy nhập tỉ số để chốt trận.", match.TournamentId, match.Id);
            await NotifyTournamentAsync((await RepresentativesAsync(match.Participant1!)).Concat(await RepresentativesAsync(match.Participant2!)), "Tỉ số chờ Ban tổ chức chốt",
                $"{where}: {WaitOrganizerMessage}", match.TournamentId, match.Id);
        }

        /// <summary>Điền tỉ số tự báo đang mở và quyền của người đang xem vào chi tiết trận</summary>
        private async Task FillScoreReportsAsync(MatchDetailResponse detail, BracketMatch match, Guid? userId)
        {
            if (match.Status == "FINISHED") return;
            var open = await _context.MatchScoreSubmissions.AsNoTracking()
                .Where(s => s.BracketMatchId == match.Id && OpenScoreReportStatuses.Contains(s.Status)).OrderBy(s => s.CreatedAt).ToListAsync();
            detail.ScoreReports = open.Select(s =>
            {
                var score = JsonSerializer.Deserialize<ReportedScore>(s.ScoreJson)!;
                var scores = score.Sets.Select(x => new MatchSetScoreResponse { SetNumber = x.SetNumber, ScoreP1 = x.ScoreP1, ScoreP2 = x.ScoreP2 }).ToList();
                if (score.TiebreakP1.HasValue && score.TiebreakP2.HasValue)
                    scores.Add(new MatchSetScoreResponse { SetNumber = SportScoringRules.TiebreakSetNumber, ScoreP1 = score.TiebreakP1.Value, ScoreP2 = score.TiebreakP2.Value, IsTiebreak = true });
                return new MatchScoreReportResponse
                {
                    Id = s.Id, ParticipantId = s.ParticipantId, Status = s.Status, Scores = scores, CreatedAt = s.CreatedAt, DisputeReason = s.DisputeReason,
                    ConfirmDeadline = s.Status == ScoreSubmissionStatuses.Pending ? s.CreatedAt.AddMinutes(TournamentRules.ScoreConfirmMinutes) : null
                };
            }).ToList();

            if (userId != null) (detail.CanReportScore, detail.CanRespondScore) = await ScoreRightsAsync(match, open, userId.Value);
        }

        /// <summary>Người này được gửi / được trả lời tỉ số của trận chưa có kết quả không. open: các tỉ số tự báo đang mở của trận</summary>
        private async Task<(bool CanReport, bool CanRespond)> ScoreRightsAsync(BracketMatch match, IEnumerable<MatchScoreSubmission> open, Guid userId)
        {
            if (open.Any(s => s.Status == ScoreSubmissionStatuses.Disputed)) return default;
            var side = await ReportSideAsync(match, userId);
            if (side == null) return default;
            return (await ReportBlockedAsync(match, userId) == null, open.Any(s => s.ParticipantId != side) && !match.Tournament.IsLocked);
        }

        #endregion
    }
}
