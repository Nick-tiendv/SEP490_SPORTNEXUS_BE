using Microsoft.EntityFrameworkCore;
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
    /// - Giải chờ Admin duyệt quá hạn thì tự từ chối
    /// - Trận mà người đăng nhập là trọng tài (lối tắt vào trang nhập điểm)
    /// - Ban tổ chức / Admin xử lý khiếu nại kết quả trận
    /// </summary>
    public partial class TournamentService
    {
        /// <summary>
        /// Job: giải chờ duyệt quá hạn duyệt 24h (giải cũ chưa có hạn duyệt thì theo hạn đăng ký / ngày bắt đầu) mà chưa duyệt
        /// thì tự từ chối, trả các ca đang giữ, hoàn 100% tiền thuê sân và báo Ban tổ chức
        /// </summary>
        private async Task<int> ProcessExpiredApprovalsAsync(DateTimeOffset now)
        {
            var expired = await _context.Tournaments
                .Where(t => !t.IsDeleted
                    && (t.ApprovalStatus == TournamentApprovalStatuses.PendingOwner || t.ApprovalStatus == TournamentApprovalStatuses.PendingAdmin)
                    && ((t.ApprovalDeadline != null && t.ApprovalDeadline <= now)
                        || (t.RegistrationDeadline != null && t.RegistrationDeadline <= now) || (t.RegistrationDeadline == null && t.StartDate != null && t.StartDate <= now)))
                .Select(t => t.Id).Take(50).ToListAsync();
            int done = 0;
            foreach (var id in expired)
            {
                var waitingFor = "Quản trị viên";
                var result = await RejectPendingCoreAsync(id, t =>
                {
                    if (t.ApprovalStatus == TournamentApprovalStatuses.PendingOwner) waitingFor = "chủ sân";
                    return $"Quá hạn mà {waitingFor} chưa duyệt yêu cầu tổ chức giải.";
                });
                if (result == null) continue;
                done++;
                await NotifyTournamentAsync(new[] { result.Value.Tour.OrganizerId }, "Yêu cầu tổ chức giải đã hết hạn",
                    $"Giải \"{result.Value.Tour.Name}\" bị từ chối tự động: {result.Value.Tour.ApprovalNote}"
                    + (result.Value.Released > 0 ? $" Đã trả {result.Value.Released} ca sân đang giữ" : "")
                    + (result.Value.Refunded > 0 ? $", hoàn {result.Value.Refunded:N0} Điểm tiền thuê sân về ví." : (result.Value.Released > 0 ? "." : "")), result.Value.Tour.Id);
            }
            return done;
        }

        /// <summary>
        /// Từ chối 1 giải đang chờ duyệt (khóa dòng giải, đọc lại trạng thái): trả ca đang giữ, hoàn 100% tiền thuê sân.
        /// null = giải không còn ở trạng thái chờ duyệt (đã được xử lý trước)
        /// </summary>
        private async Task<(Tournament Tour, int Released, decimal Refunded)?> RejectPendingCoreAsync(Guid tournamentId, Func<Tournament, string> note)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = {tournamentId} FOR UPDATE");
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return null;
            await _context.Entry(tour).ReloadAsync();
            if (!TournamentApprovalStatuses.IsPending(tour.ApprovalStatus)) return null;
            tour.ApprovalNote = note(tour);
            tour.ApprovalStatus = TournamentApprovalStatuses.Rejected;
            var (released, refunded) = await TournamentRentalHelper.ReturnPendingAsync(_context, _walletRepo, _configuration, tour.Id);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return (tour, released, refunded);
        }

        /// <summary>Ban tổ chức rút yêu cầu tổ chức giải đang chờ duyệt: trả ca đang giữ, hoàn 100% tiền thuê sân</summary>
        public async Task<ApiResponse<object?>> WithdrawRequestAsync(Guid actorId, Guid tournamentId)
        {
            var tour = await _context.Tournaments.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId) return Res(403, "Chỉ Ban tổ chức của giải mới được rút yêu cầu.");
            if (!TournamentApprovalStatuses.IsPending(tour.ApprovalStatus)) return Res(400, "Giải không ở trạng thái chờ duyệt, không thể rút yêu cầu.");

            var result = await RejectPendingCoreAsync(tournamentId, _ => "Ban tổ chức đã rút yêu cầu tổ chức giải.");
            if (result == null) return Res(400, "Trạng thái giải vừa thay đổi, vui lòng tải lại.");
            var (_, released, refunded) = result.Value;
            return Res(200, "Đã rút yêu cầu tổ chức giải." + (released > 0 ? $" Đã trả {released} ca sân" : "")
                + (refunded > 0 ? $", hoàn {refunded:N0} Điểm tiền thuê sân về ví." : (released > 0 ? "." : "")),
                new { tournamentId, releasedSlots = released, refundedCourtRent = refunded });
        }

        /// <summary>
        /// Trận của các giải chưa kết thúc mà người đăng nhập là trọng tài (nhập tỉ số) hoặc nhân sự điểm danh (staffRole = CHECKIN, quét mã);
        /// isAssignedOfficial = được phân công trọng tài đúng trận đó
        /// </summary>
        public async Task<ApiResponse<object?>> GetMyStaffMatchesAsync(Guid userId)
        {
            var staff = await _context.TournamentStaffs.AsNoTracking()
                .Where(s => s.AccountId == userId && !s.IsDeleted && !s.Tournament.IsDeleted
                    && (s.Role == TournamentStaffRoles.Referee || s.Role == TournamentStaffRoles.CheckIn)
                    && s.Tournament.Status != TournamentStatus.FINISHED && s.Tournament.Status != TournamentStatus.CANCELLED)
                .Select(s => new { s.Id, s.TournamentId, s.Role })
                .ToListAsync();
            if (staff.Count == 0) return Res(200, "Bạn chưa là trọng tài / nhân sự điểm danh của giải nào", new List<StaffMatchResponse>());

            var tournamentIds = staff.Select(s => s.TournamentId).Distinct().ToList();
            var staffIds = staff.Select(s => s.Id).ToList();
            var assigned = (await _context.MatchOfficials.AsNoTracking().Where(o => staffIds.Contains(o.TournamentStaffId) && !o.IsDeleted)
                .Select(o => o.BracketMatchId).ToListAsync()).ToHashSet();

            var matches = await _context.BracketMatches.AsNoTracking()
                .Where(m => !m.IsDeleted && !m.Tournament.IsDeleted && m.Tournament.Status != TournamentStatus.CANCELLED
                    && tournamentIds.Contains(m.TournamentId))
                .Include(m => m.Tournament).ThenInclude(t => t.Facility)
                .Include(m => m.CourtSlot).ThenInclude(s => s!.Court).ThenInclude(c => c.Facility)
                .Include(m => m.Participant1).ThenInclude(p => p!.User)
                .Include(m => m.Participant1).ThenInclude(p => p!.Team)
                .Include(m => m.Participant2).ThenInclude(p => p!.User)
                .Include(m => m.Participant2).ThenInclude(p => p!.Team)
                .Take(500).ToListAsync();

            var presence = await TournamentMatchTickets.PresenceAsync(_context, matches
                .Select(m => new TournamentMatchTickets.MatchSides(m.Id, m.Participant1Id, m.Participant1?.TeamId, m.Participant2Id, m.Participant2?.TeamId,
                    SportFormatRules.MinPresent(m.Tournament.SportFormatJson))).ToList());
            var data = matches
                .Select(m =>
                {
                    var s = staff.First(x => x.TournamentId == m.TournamentId);
                    return new StaffMatchResponse
                    {
                        MatchId = m.Id, TournamentId = m.TournamentId, TournamentName = m.Tournament.Name, StaffRole = s.Role,
                        IsAssignedOfficial = assigned.Contains(m.Id), RoundName = m.RoundName, Status = m.Status, LiveState = LiveState(m), ScoredByReferee = m.ScoredByReferee,
                        Participant1Name = mParticipantDisplayName(m.Participant1), Participant2Name = mParticipantDisplayName(m.Participant2),
                        StartTime = m.EffectiveStart, EndTime = m.EffectiveEnd, CourtName = m.CourtSlot?.Court?.Name,
                        FacilityName = (m.CourtSlot?.Court.Facility ?? m.Tournament.Facility)?.Name,
                        Participant1CheckedIn = presence.GetValueOrDefault(m.Id).P1,
                        Participant2CheckedIn = presence.GetValueOrDefault(m.Id).P2
                    };
                })
                .OrderByDescending(x => x.IsAssignedOfficial).ThenBy(x => x.Status == "FINISHED")
                .ThenBy(x => x.StartTime == null).ThenBy(x => x.StartTime)
                .ToList();
            return Res(200, data.Count == 0 ? "Giải chưa có trận đấu" : "Success", data);
        }

        private static readonly ReportStatus[] OpenComplaintStatuses = { ReportStatus.PENDING, ReportStatus.OWNER_RESPONDED };

        /// <summary>Khiếu nại kết quả trận của giải. status: OPEN (mặc định, đang mở) | ALL</summary>
        public async Task<ApiResponse<object?>> GetMatchComplaintsAsync(Guid actorId, Guid tournamentId, string? status, bool isAdmin = false)
        {
            var tour = await FindTournamentAsync(tournamentId);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            bool onlyOpen = !string.Equals(status?.Trim(), "ALL", StringComparison.OrdinalIgnoreCase);

            var matchQuery = _context.BracketMatches.AsNoTracking()
                .Where(m => !m.IsDeleted && m.TournamentId == tournamentId);
            var matchIds = await matchQuery.Select(m => m.Id).ToListAsync();
            var reports = await _context.SystemReports.AsNoTracking().Include(r => r.Reporter)
                .Where(r => r.TargetType == ReportTargetType.MATCH && !r.IsDeleted && r.TargetObjectId != null && matchIds.Contains(r.TargetObjectId.Value)
                    && (!onlyOpen || OpenComplaintStatuses.Contains(r.Status)))
                .OrderByDescending(r => r.CreatedAt).ToListAsync();

            var ids = reports.Select(r => r.TargetObjectId!.Value).Distinct().ToList();
            var matches = await matchQuery.Where(m => ids.Contains(m.Id))
                .Include(m => m.Tournament)
                .Include(m => m.Participant1).ThenInclude(p => p!.User)
                .Include(m => m.Participant1).ThenInclude(p => p!.Team)
                .Include(m => m.Participant2).ThenInclude(p => p!.User)
                .Include(m => m.Participant2).ThenInclude(p => p!.Team)
                .Include(m => m.Winner).ThenInclude(p => p!.User)
                .Include(m => m.Winner).ThenInclude(p => p!.Team)
                .ToDictionaryAsync(m => m.Id);

            var data = reports.Select(r =>
            {
                var m = matches.GetValueOrDefault(r.TargetObjectId!.Value);
                return new MatchComplaintResponse
                {
                    Id = r.Id, MatchId = r.TargetObjectId!.Value, TournamentId = m?.TournamentId ?? tournamentId, TournamentName = m?.Tournament.Name,
                    RoundName = m?.RoundName, Participant1Name = mParticipantDisplayName(m?.Participant1), Participant2Name = mParticipantDisplayName(m?.Participant2),
                    WinnerName = mParticipantDisplayName(m?.Winner), ReporterId = r.ReporterId, ReporterName = r.Reporter?.FullName,
                    Reason = r.Reason, Description = r.Description, EvidenceImageUrls = ParseUrls(r.EvidenceImageUrls),
                    Status = r.Status.ToString(), ResolutionNote = r.AdminNote ?? r.OrganizerDecisionNote, CreatedAt = r.CreatedAt,
                    ResolvedAt = r.ResolvedAt ?? r.OrganizerDecidedAt
                };
            }).ToList();
            return Res(200, data.Count == 0 ? "Không có khiếu nại" : "Success", data);
        }

        /// <summary>
        /// Đóng khiếu nại kết quả trận: KEEP_SCORE giữ tỉ số (khiếu nại bị bác, REJECTED); UPDATE_SCORE sửa tỉ số theo luật như nhập điểm
        /// (khiếu nại được chấp nhận, RESOLVED_NO_REFUND). Sửa tỉ số đặt lại mốc khiếu nại, Elo tính lại khi hết hạn và không còn khiếu nại mở
        /// </summary>
        public async Task<ApiResponse<object?>> ResolveMatchComplaintAsync(Guid actorId, Guid complaintId, ResolveMatchComplaintRequest request, bool isAdmin = false)
        {
            var action = request?.Action?.Trim().ToUpperInvariant();
            if (action is not ("KEEP_SCORE" or "UPDATE_SCORE")) return Res(400, "Hành động chỉ nhận: KEEP_SCORE, UPDATE_SCORE.");
            var note = request!.Note?.Trim();
            if (note?.Length > 2000) return Res(400, "Ghi chú tối đa 2000 ký tự.");
            if (action == "UPDATE_SCORE" && request.Score == null) return Res(400, "Vui lòng nhập tỉ số mới (score) khi sửa tỉ số.");

            var report = await _context.SystemReports.FirstOrDefaultAsync(r => r.Id == complaintId && r.TargetType == ReportTargetType.MATCH && !r.IsDeleted);
            if (report == null || report.TargetObjectId == null) return Res(404, "Không tìm thấy khiếu nại kết quả trận.");
            var match = await _context.BracketMatches.Include(m => m.Tournament).FirstOrDefaultAsync(m => m.Id == report.TargetObjectId.Value && !m.IsDeleted);
            if (match == null) return Res(404, "Trận đấu không tồn tại.");
            if (match.Tournament.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền xử lý khiếu nại của giải này.");
            if (!OpenComplaintStatuses.Contains(report.Status)) return Res(400, "Khiếu nại đã được xử lý trước đó.");
            // Khiếu nại đã chuyển Admin phân xử: chỉ Admin được đóng
            if (report.IsEscalatedToAdmin && !isAdmin)
                return Res(400, "Khiếu nại đã được chuyển Admin phân xử, Ban tổ chức không thể thay đổi quyết định.");

            if (action == "UPDATE_SCORE")
            {
                var scoreRes = await ScoreMatchAsync(actorId, match.Id, request.Score!, isAdmin, viaComplaint: true);
                if (scoreRes.StatusCode != 200) return scoreRes;
                report = await _context.SystemReports.FirstAsync(r => r.Id == complaintId);
            }

            var now = DateTimeOffset.UtcNow;
            var resolutionNote = string.IsNullOrEmpty(note) ? (action == "UPDATE_SCORE" ? "Ban tổ chức đã sửa tỉ số." : "Ban tổ chức giữ nguyên tỉ số.") : note;
            report.Status = action == "UPDATE_SCORE" ? ReportStatus.RESOLVED_NO_REFUND : ReportStatus.REJECTED;
            report.UpdatedAt = now;
            bool byAdmin = isAdmin && match.Tournament.OrganizerId != actorId;
            if (byAdmin)
            {
                // Admin phân xử: kết luận cuối cùng; đóng yêu cầu phân xử (nếu có) để Elo của trận được tính
                report.AdminNote = resolutionNote;
                report.ResolvedByAdminId = actorId;
                report.ResolvedAt = now;
                if (report.IsEscalatedToAdmin && report.EscalationClosedAt == null) report.EscalationClosedAt = now;
            }
            else
            {
                // Ban tổ chức quyết định: người khiếu nại vẫn được chuyển Admin trong 24 giờ (POST /match-complaints/{id}/escalate)
                report.OrganizerDecisionNote = resolutionNote;
                report.OrganizerDecidedAt = now;
            }
            await _context.SaveChangesAsync();

            await NotifyTournamentAsync(new[] { report.ReporterId }, "Khiếu nại kết quả trận đã được xử lý",
                $"{match.Tournament.Name} - {match.RoundName}: " + (action == "UPDATE_SCORE" ? "tỉ số đã được sửa." : "giữ nguyên tỉ số.")
                + $" {resolutionNote}"
                + (byAdmin ? "" : $" Nếu không đồng ý, bạn có thể yêu cầu Admin phân xử trước {VietnamTime.Format(now + ReportService.MatchEscalationWindow)}."),
                match.TournamentId, match.Id);

            return Res(200, action == "UPDATE_SCORE" ? "Đã sửa tỉ số và đóng khiếu nại." : "Đã giữ nguyên tỉ số và đóng khiếu nại.",
                new { complaintId = report.Id, matchId = match.Id, status = report.Status.ToString(), note = resolutionNote });
        }

        private static List<string> ParseUrls(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new();
            try { return JsonSerializer.Deserialize<List<string>>(json) ?? new(); }
            catch (JsonException) { return new(); }
        }
    }
}
