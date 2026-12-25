using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Việc định kỳ của giải đấu:
    /// - Giải chờ duyệt quá hạn duyệt 24h mà chưa duyệt: tự từ chối, trả ca, hoàn tiền thuê sân, báo Ban tổ chức
    /// - Ca đã đá xong: chuyển tiền thuê sân cho chủ sân; giải quá ngày kết thúc chưa xong: nhắc Ban tổ chức, rồi chuyển Admin chốt
    /// - Hết hạn đăng ký mà bảng đấu thiếu người: báo Ban tổ chức chọn hủy / gia hạn / vẫn thi đấu trong Tournament:DecisionWindowMinutes (mặc định 24 giờ); quá hạn không chọn thì tự hủy, hoàn 100% lệ phí
    /// - Quá giờ thi đấu 15 phút mà chỉ 1 bên đã check-in: bên vắng bị xử thua (walkover) và trừ điểm Fair Play
    /// - Trận đã có kết quả, hết hạn khiếu nại (MatchComplaintMinutes, mặc định 15 phút) và không còn khiếu nại đang mở: cộng / trừ Elo
    /// </summary>
    public partial class TournamentService
    {
        /// <summary>Hạn Ban tổ chức quyết định với bảng thiếu người (Tournament:DecisionWindowMinutes, mặc định 24 giờ)</summary>
        public static TimeSpan RegistrationDecisionWindow => TournamentRules.DecisionWindow;
        /// <summary>Nhắc người thi đấu mở mã QR của trận để điểm danh khi còn không quá khoảng này tới giờ trận</summary>
        public static TimeSpan MatchRemindBefore => TournamentRules.MatchRemindBefore;
        public const int DefaultMinParticipants = 2;

        public async Task<int> ProcessDueAsync(DateTimeOffset now, CancellationToken ct = default)
        {
            int done = await ProcessExpiredApprovalsAsync(now);
            // Trước khi chuyển tiền thuê các ca đã qua giờ: yêu cầu cơ sở phụ quá hạn phải hoàn 100%
            done += await ProcessExpiredFacilityRequestsAsync(now);
            done += await ProcessRegistrationDeadlinesAsync(now);
            done += await ProcessMatchRemindersAsync(now);
            done += await ProcessMatchNoShowsAsync(now);
            done += await ProcessPendingRatingsAsync(now);
            done += await ProcessRefereeRatingsAsync(now);
            done += await ProcessRentalPayoutsAsync(now);
            done += await ProcessOverdueTournamentsAsync(now);
            return done;
        }

        /// <summary>
        /// Tính Elo cho các trận đã hết hạn khiếu nại kết quả mà không có khiếu nại đang mở (khiếu nại được xử lý xong thì lần chạy sau tính).
        /// Sửa tỉ số đặt lại mốc hết hạn và chờ tính lại. Giải đã hủy không tính Elo
        /// </summary>
        public async Task<int> ProcessPendingRatingsAsync(DateTimeOffset now)
        {
            var candidates = await _context.BracketMatches.Include(m => m.Tournament)
                .Where(m => !m.IsDeleted && m.Status == "FINISHED" && m.RatingAppliedAt == null && m.FinishedAt != null && m.FinishedAt <= now
                    && m.Tournament.Status != TournamentStatus.CANCELLED
                    && !_context.SystemReports.Any(r => r.TargetType == ReportTargetType.MATCH && r.TargetObjectId == m.Id && !r.IsDeleted
                        && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED || (r.IsEscalatedToAdmin && r.EscalationClosedAt == null))))
                .OrderBy(m => m.FinishedAt).Take(200).ToListAsync();
            int done = 0;
            foreach (var m in candidates.Where(m => m.FinishedAt!.Value.AddMinutes(m.Tournament.MatchComplaintMinutes ?? TournamentRules.MatchComplaintMinutes) <= now))
            {
                await SportRatingHelper.ApplyMatchAsync(_context, m);
                m.RatingAppliedAt = now;
                await _context.SaveChangesAsync();
                done++;
            }
            return done;
        }

        private Task<int> CompetitorCountAsync(Guid tournamentId) =>
            _context.TournamentParticipants.Where(p => p.TournamentId == tournamentId && !p.IsDeleted)
                .Select(p => p.TeamId ?? p.Id).Distinct().CountAsync();

        private async Task<int> ProcessRegistrationDeadlinesAsync(DateTimeOffset now)
        {
            int done = 0;
            var closing = await _context.Tournaments
                .Where(t => !t.IsDeleted && t.Status == TournamentStatus.OPEN && !t.IsLocked
                    && t.ApprovalStatus == TournamentApprovalStatuses.Approved && t.RegistrationDeadline != null && t.RegistrationDeadline <= now
                    && (t.CloseDecisionDueAt == null || t.CloseDecisionDueAt <= now))
                .Take(50).ToListAsync();
            foreach (var t in closing)
            {
                int count = await CompetitorCountAsync(t.Id);
                if (count >= (t.MinParticipants ?? DefaultMinParticipants)) continue;
                if (t.CloseDecisionDueAt == null)
                {
                    t.CloseDecisionDueAt = now + RegistrationDecisionWindow;
                    await _context.SaveChangesAsync();
                    bool hasRent = await _context.TournamentCourtRentals.AnyAsync(r => r.TournamentId == t.Id && !r.IsDeleted && r.Status == TournamentRentalStatuses.Held);
                    await NotifyTournamentAsync(new[] { t.OrganizerId }, "Bảng đấu chưa đủ người",
                        $"Bảng \"{t.Name}\" hết hạn đăng ký với {count}/{t.MinParticipants ?? DefaultMinParticipants} đấu thủ. Hãy chọn hủy, gia hạn đăng ký hoặc vẫn thi đấu trong {TournamentRules.DecisionWindowLabel}; quá hạn hệ thống sẽ tự hủy và hoàn lệ phí."
                        + (hasRent ? $" Khi hủy, tiền thuê các ca chưa đá được hoàn theo mốc hủy đặt sân, tối thiểu {ShortOfPlayersMinRentRefundPercent:0}%." : ""), t.Id);
                }
                else
                {
                    _context.ChangeTracker.Clear();
                    await CancelTournamentCoreAsync(t.OrganizerId, t.Id, $"Không đủ số lượng đấu thủ và Ban tổ chức không quyết định trong {TournamentRules.DecisionWindowLabel}.", false, organizerFault: false, bySystem: true);
                }
                done++;
            }
            return done;
        }

        /// <summary>Ban tổ chức quyết định với bảng đấu thiếu người: CANCEL (hủy, hoàn 100%) | EXTEND (gia hạn đăng ký) | CONTINUE (vẫn thi đấu, cần ≥ 2)</summary>
        public async Task<ApiResponse<object?>> DecideRegistrationAsync(Guid actorId, Guid tournamentId, RegistrationDecisionRequest request, bool isAdmin = false)
        {
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            if (tour.Status != TournamentStatus.OPEN || tour.CloseDecisionDueAt == null)
                return Res(400, "Bảng đấu không ở trạng thái chờ quyết định (chỉ khi hết hạn đăng ký mà thiếu người).");

            var decision = request?.Decision?.Trim().ToUpperInvariant();
            int count = await CompetitorCountAsync(tour.Id);
            switch (decision)
            {
                case "CANCEL":
                    // Hủy do thiếu người khi hết hạn đăng ký: không tính vi phạm cho Ban tổ chức
                    return await CancelTournamentCoreAsync(actorId, tour.Id, string.IsNullOrWhiteSpace(request!.Reason) ? "Không đủ số lượng đấu thủ." : request.Reason, isAdmin, organizerFault: false);
                case "EXTEND":
                    var deadline = request!.NewDeadline;
                    if (deadline == null || deadline <= DateTimeOffset.UtcNow) return Res(400, "Hạn đăng ký mới phải sau thời điểm hiện tại.");
                    if (tour.StartDate.HasValue && deadline > tour.StartDate) return Res(400, "Hạn đăng ký mới không được sau giờ bắt đầu giải.");
                    tour.RegistrationDeadline = deadline;
                    tour.CloseDecisionDueAt = null;
                    await _context.SaveChangesAsync();
                    return Res(200, $"Đã gia hạn đăng ký tới {VietnamTime.Format(deadline.Value)}.");
                case "CONTINUE":
                    if (count < 2) return Res(400, "Cần ít nhất 2 đấu thủ / đội để thi đấu.");
                    tour.MinParticipants = count;
                    tour.CloseDecisionDueAt = null;
                    await _context.SaveChangesAsync();
                    return Res(200, $"Bảng đấu sẽ thi đấu với {count} đấu thủ / đội. Hãy sinh sơ đồ thi đấu.");
                default:
                    return Res(400, "Quyết định chỉ nhận: CANCEL, EXTEND, CONTINUE.");
            }
        }

        /// <summary>
        /// Job: trận đã xếp ca bắt đầu trong 60 phút tới, chưa nhắc: báo người thi đấu 2 bên (cả thành viên đội) mở mã QR của trận
        /// để điểm danh (mỗi trận điểm danh riêng, vắng quá 15 phút sau giờ trận bị xử thua). Mỗi trận nhắc 1 lần
        /// </summary>
        private async Task<int> ProcessMatchRemindersAsync(DateTimeOffset now)
        {
            var until = now + MatchRemindBefore;
            var due = await _context.BracketMatches
                .Include(m => m.Tournament).Include(m => m.CourtSlot).ThenInclude(s => s!.Court)
                .Where(m => !m.IsDeleted && m.Status == "SCHEDULED" && m.CheckInRemindedAt == null && m.Participant1Id != null && m.Participant2Id != null
                    && m.CourtSlot != null && (m.StartTime ?? m.CourtSlot.StartTime) > now && (m.StartTime ?? m.CourtSlot.StartTime) <= until
                    && !m.Tournament.IsDeleted && m.Tournament.Status == TournamentStatus.IN_PROGRESS)
                .Take(50).ToListAsync();
            foreach (var m in due)
            {
                m.CheckInRemindedAt = now;
                await _context.SaveChangesAsync();
                var userIds = await GetParticipantUserIdsAsync(new[] { m.Participant1Id!.Value, m.Participant2Id!.Value });
                await NotifyTournamentAsync(userIds, "Trận đấu sắp bắt đầu",
                    $"Trận {m.RoundName} giải \"{m.Tournament.Name}\" bắt đầu lúc {VietnamTime.Format(m.EffectiveStart!.Value)}"
                    + (m.CourtSlot!.Court == null ? "" : $" tại {m.CourtSlot.Court.Name}")
                    + $". Mở mã QR của trận trong vé giải để điểm danh (từ {SportFormatRules.CheckInOpenBeforeMinutes(m.Tournament.SportFormatJson)} phút trước giờ trận); "
                    + $"vắng quá {SportFormatRules.NoShowWait(m.Tournament.SportFormatJson).TotalMinutes:0} phút sau giờ trận sẽ bị xử thua"
                    + (SportFormatRules.MinPresent(m.Tournament.SportFormatJson) is > 1 and var min ? $" (mỗi đội cần ít nhất {min} người điểm danh)." : "."), m.TournamentId, m.Id);
            }
            return due.Count;
        }

        private async Task<int> ProcessMatchNoShowsAsync(DateTimeOffset now)
        {
            // Thời gian chờ theo thể thức của từng giải (ít nhất 1 phút): lọc thô theo 1 phút rồi xét đúng mốc của giải
            var cutoff = now - TimeSpan.FromMinutes(1);
            var candidates = await _context.BracketMatches.AsNoTracking()
                .Where(m => !m.IsDeleted && m.Status == "SCHEDULED" && m.Participant1Id != null && m.Participant2Id != null
                    && m.CourtSlot != null && (m.StartTime ?? m.CourtSlot.StartTime) <= cutoff && (m.EndTime ?? m.CourtSlot.EndTime) > now.AddDays(-1)
                    // Trận đã bấm bắt đầu thì không xử vắng; giải tự điều phối sân: trận chưa gọi mới chỉ có giờ dự kiến
                    && m.StartedAt == null && (m.Tournament.AutoRunMode == null || m.CalledAt != null)
                    && m.Tournament.Status == TournamentStatus.IN_PROGRESS)
                .OrderBy(m => m.StartTime ?? m.CourtSlot!.StartTime)
                .Select(m => new { m.Id, m.TournamentId, m.Participant1Id, m.Participant2Id, m.Tournament.OrganizerId, m.Tournament.Name,
                    m.Tournament.SportFormatJson, Start = m.StartTime ?? m.CourtSlot!.StartTime })
                .Take(200).ToListAsync();
            var due = candidates.Where(m => m.Start <= now - SportFormatRules.NoShowWait(m.SportFormatJson)).Take(50).ToList();
            int done = 0;
            foreach (var m in due)
            {
                int minPresent = SportFormatRules.MinPresent(m.SportFormatJson);
                bool p1 = await SidePresentAsync(m.Participant1Id!.Value, m.Id, minPresent);
                bool p2 = await SidePresentAsync(m.Participant2Id!.Value, m.Id, minPresent);
                if (p1 == p2) continue; // cả 2 cùng có mặt / cùng vắng: Ban tổ chức tự xử lý
                var winner = p1 ? m.Participant1Id.Value : m.Participant2Id.Value;
                var absent = p1 ? m.Participant2Id.Value : m.Participant1Id.Value;
                // Bên vắng đã điểm danh kiểu cũ (cả giải, trước khi đổi sang điểm danh theo trận): không tự xử thua, Ban tổ chức tự xử lý
                if (await LegacyCheckedInAsync(absent)) continue;
                _context.ChangeTracker.Clear();
                var res = await UpdateScoreAndAdvanceAsync(m.OrganizerId, m.Id, new UpdateMatchScoreRequest { ResultType = MatchResultTypes.Walkover, WinnerId = winner }, isAdmin: true);
                if (res.StatusCode != 200) continue;
                foreach (var userId in await GetParticipantUserIdsAsync(new[] { absent }))
                    await FairPlayRules.ApplyAsync(_context, userId, FairPlayRules.NoShowPenalty, FairPlayRules.SourceNoShow,
                        $"Không có mặt thi đấu giải \"{m.Name}\" (xử thua)", m.Id);
                await _context.SaveChangesAsync();
                done++;
            }
            return done;
        }

        /// <summary>Bên này có lượt điểm danh cả giải cũ (không gắn trận): chỉ có ở giải đang diễn ra lúc đổi sang điểm danh theo trận</summary>
        private async Task<bool> LegacyCheckedInAsync(Guid participantId)
        {
            var p = await _context.TournamentParticipants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == participantId);
            if (p == null) return false;
            var sideIds = await CheckInService.SideIdsAsync(_context, p);
            return await _context.CheckInLogs.AnyAsync(c => !c.IsDeleted && c.BracketMatchId == null
                && c.TournamentParticipantId != null && sideIds.Contains(c.TournamentParticipantId.Value));
        }

        /// <summary>1 bên đã điểm danh trận này: đấu thủ đơn đã quét mã của trận, hoặc đội có ít nhất minPresent thành viên (theo thể thức) đã quét mã của trận</summary>
        private async Task<bool> SidePresentAsync(Guid participantId, Guid matchId, int minPresent)
        {
            var p = await _context.TournamentParticipants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == participantId);
            if (p == null) return false;
            var sideIds = await CheckInService.SideIdsAsync(_context, p);
            int present = await _context.CheckInLogs.Where(c => !c.IsDeleted && c.BracketMatchId == matchId
                && c.TournamentParticipantId != null && sideIds.Contains(c.TournamentParticipantId.Value))
                .Select(c => c.TournamentParticipantId).Distinct().CountAsync();
            return present >= (p.TeamId.HasValue ? Math.Max(1, minPresent) : 1);
        }
    }
}
