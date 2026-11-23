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
    /// - Duyệt 2 cấp giải do người ngoài tổ chức: chủ sân đồng ý (PENDING_OWNER → PENDING_ADMIN) rồi Admin duyệt công khai
    /// - Trận mà người đăng nhập là trọng tài / người nhập điểm (lối tắt vào trang nhập điểm)
    /// - Ban tổ chức / Admin xử lý khiếu nại kết quả trận
    /// </summary>
    public partial class TournamentService
    {
        /// <summary>Chủ sân đồng ý / từ chối cho người ngoài tổ chức giải tại cơ sở của mình (từ chối bắt buộc lý do)</summary>
        public async Task<ApiResponse<object?>> OwnerReviewAsync(Guid ownerId, Guid tournamentId, bool approve, string? note)
        {
            note = note?.Trim();
            if (!approve && string.IsNullOrEmpty(note)) return Res(400, "Vui lòng nhập lý do từ chối.");
            if (note?.Length > 500) return Res(400, "Ghi chú tối đa 500 ký tự.");

            var tour = await _context.Tournaments.Include(t => t.Facility).FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return Res(404, "Giải đấu không tồn tại.");
            if (tour.ParentTournamentId != null) return Res(400, "Chỉ duyệt được giải tổng; các bảng con được duyệt theo.");
            if (tour.Facility.OwnerId != ownerId) return Res(403, "Giải đấu không tổ chức tại cơ sở của bạn.");
            if (tour.ApprovalStatus != TournamentApprovalStatuses.PendingOwner) return Res(400, "Giải đấu không ở trạng thái chờ chủ sân đồng ý.");

            var now = DateTimeOffset.UtcNow;
            var all = await _context.Tournaments.Where(t => (t.Id == tournamentId || t.ParentTournamentId == tournamentId) && !t.IsDeleted).ToListAsync();
            foreach (var t in all)
            {
                t.ApprovalStatus = approve ? TournamentApprovalStatuses.PendingAdmin : TournamentApprovalStatuses.Rejected;
                t.OwnerNote = string.IsNullOrEmpty(note) ? null : note;
                if (approve) t.OwnerApprovedAt = now;
                else t.ApprovalNote = note;
            }
            await _context.SaveChangesAsync();

            if (approve)
            {
                await NotifyTournamentAsync(new[] { tour.OrganizerId }, "Chủ sân đã đồng ý cho tổ chức giải",
                    $"Chủ sân {tour.Facility.Name} đã đồng ý cho tổ chức giải \"{tour.Name}\". Giải đang chờ Quản trị viên duyệt công khai.", tour.Id);
                var adminIds = await _context.Accounts.AsNoTracking()
                    .Where(a => a.Role.Name == "Admin" && a.IsActive && !a.IsDeleted).Select(a => a.Id).ToListAsync();
                await NotifyTournamentAsync(adminIds, "Có giải đấu chờ duyệt",
                    $"Giải \"{tour.Name}\" tại {tour.Facility.Name} đã được chủ sân đồng ý, chờ Quản trị viên duyệt công khai.", tour.Id);
            }
            else
                await NotifyTournamentAsync(new[] { tour.OrganizerId }, "Chủ sân từ chối yêu cầu tổ chức giải",
                    $"Chủ sân {tour.Facility.Name} không đồng ý cho tổ chức giải \"{tour.Name}\". Lý do: {note}", tour.Id);

            return Res(200, approve ? "Đã đồng ý cho tổ chức giải, chờ Quản trị viên duyệt." : "Đã từ chối yêu cầu tổ chức giải.",
                new { tournamentId = tour.Id, approvalStatus = tour.ApprovalStatus, ownerApprovedAt = tour.OwnerApprovedAt, ownerNote = tour.OwnerNote });
        }

        /// <summary>
        /// Job: giải chờ duyệt (chờ chủ sân / chờ Admin) đã quá hạn đăng ký (giải cũ không có hạn thì theo ngày bắt đầu) mà chưa duyệt
        /// thì tự từ chối và báo Ban tổ chức
        /// </summary>
        private async Task<int> ProcessExpiredApprovalsAsync(DateTimeOffset now)
        {
            var expired = await _context.Tournaments
                .Where(t => t.ParentTournamentId == null && !t.IsDeleted
                    && (t.ApprovalStatus == TournamentApprovalStatuses.PendingOwner || t.ApprovalStatus == TournamentApprovalStatuses.PendingAdmin)
                    && ((t.RegistrationDeadline != null && t.RegistrationDeadline <= now) || (t.RegistrationDeadline == null && t.StartDate != null && t.StartDate <= now)))
                .Take(50).ToListAsync();
            foreach (var parent in expired)
            {
                var waitingFor = parent.ApprovalStatus == TournamentApprovalStatuses.PendingOwner ? "chủ sân" : "Quản trị viên";
                var reason = $"Quá hạn mà {waitingFor} chưa duyệt yêu cầu tổ chức giải.";
                var all = await _context.Tournaments.Where(t => (t.Id == parent.Id || t.ParentTournamentId == parent.Id) && !t.IsDeleted).ToListAsync();
                foreach (var t in all)
                {
                    t.ApprovalStatus = TournamentApprovalStatuses.Rejected;
                    t.ApprovalNote = reason;
                }
                await _context.SaveChangesAsync();
                await NotifyTournamentAsync(new[] { parent.OrganizerId }, "Yêu cầu tổ chức giải đã hết hạn",
                    $"Giải \"{parent.Name}\" bị từ chối tự động: {reason}", parent.Id);
            }
            return expired.Count;
        }

        /// <summary>
        /// Trận mà người đăng nhập được nhập tỉ số với tư cách nhân sự có tài khoản (trọng tài / người nhập điểm) của giải chưa kết thúc;
        /// isAssignedOfficial = được phân công trọng tài đúng trận đó
        /// </summary>
        public async Task<ApiResponse<object?>> GetMyStaffMatchesAsync(Guid userId)
        {
            var staff = await _context.TournamentStaffs.AsNoTracking()
                .Where(s => s.AccountId == userId && !s.IsDeleted && !s.Tournament.IsDeleted
                    && (s.Role == TournamentStaffRoles.Referee || s.Role == TournamentStaffRoles.Scorer)
                    && s.Tournament.Status != TournamentStatus.FINISHED && s.Tournament.Status != TournamentStatus.CANCELLED)
                .Select(s => new { s.Id, s.TournamentId, s.Role, RootName = s.Tournament.Name })
                .ToListAsync();
            if (staff.Count == 0) return Res(200, "Bạn chưa là trọng tài / người nhập điểm của giải nào", new List<StaffMatchResponse>());

            var rootIds = staff.Select(s => s.TournamentId).Distinct().ToList();
            var staffIds = staff.Select(s => s.Id).ToList();
            var assigned = (await _context.MatchOfficials.AsNoTracking().Where(o => staffIds.Contains(o.TournamentStaffId) && !o.IsDeleted)
                .Select(o => o.BracketMatchId).ToListAsync()).ToHashSet();

            var matches = await _context.BracketMatches.AsNoTracking()
                .Where(m => !m.IsDeleted && !m.Tournament.IsDeleted && m.Tournament.Status != TournamentStatus.CANCELLED
                    && (rootIds.Contains(m.TournamentId) || (m.Tournament.ParentTournamentId != null && rootIds.Contains(m.Tournament.ParentTournamentId.Value))))
                .Include(m => m.Tournament).ThenInclude(t => t.Facility)
                .Include(m => m.CourtSlot).ThenInclude(s => s!.Court)
                .Include(m => m.Participant1).ThenInclude(p => p!.User)
                .Include(m => m.Participant1).ThenInclude(p => p!.Team)
                .Include(m => m.Participant2).ThenInclude(p => p!.User)
                .Include(m => m.Participant2).ThenInclude(p => p!.Team)
                .Take(500).ToListAsync();

            var data = matches
                .Select(m =>
                {
                    var rootId = m.Tournament.ParentTournamentId ?? m.TournamentId;
                    var s = staff.First(x => x.TournamentId == rootId);
                    return new StaffMatchResponse
                    {
                        MatchId = m.Id, TournamentId = m.TournamentId, TournamentName = m.Tournament.Name,
                        RootTournamentId = rootId, RootTournamentName = s.RootName, StaffRole = s.Role,
                        IsAssignedOfficial = assigned.Contains(m.Id), RoundName = m.RoundName, Status = m.Status,
                        Participant1Name = mParticipantDisplayName(m.Participant1), Participant2Name = mParticipantDisplayName(m.Participant2),
                        StartTime = m.CourtSlot?.StartTime, EndTime = m.CourtSlot?.EndTime, CourtName = m.CourtSlot?.Court?.Name,
                        FacilityName = m.Tournament.Facility?.Name
                    };
                })
                .OrderByDescending(x => x.IsAssignedOfficial).ThenBy(x => x.Status == "FINISHED")
                .ThenBy(x => x.StartTime == null).ThenBy(x => x.StartTime)
                .ToList();
            return Res(200, data.Count == 0 ? "Giải chưa có trận đấu" : "Success", data);
        }

        private static readonly ReportStatus[] OpenComplaintStatuses = { ReportStatus.PENDING, ReportStatus.OWNER_RESPONDED };

        /// <summary>Khiếu nại kết quả trận của giải (giải tổng: mọi bảng con). status: OPEN (mặc định, đang mở) | ALL</summary>
        public async Task<ApiResponse<object?>> GetMatchComplaintsAsync(Guid actorId, Guid tournamentId, string? status, bool isAdmin = false)
        {
            var root = await RootTournamentAsync(tournamentId);
            if (root == null) return Res(404, "Giải đấu không tồn tại.");
            if (root.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền quản lý giải đấu này.");
            bool onlyOpen = !string.Equals(status?.Trim(), "ALL", StringComparison.OrdinalIgnoreCase);

            var matchQuery = _context.BracketMatches.AsNoTracking()
                .Where(m => !m.IsDeleted && (m.TournamentId == tournamentId || m.Tournament.ParentTournamentId == tournamentId));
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
                var scoreRes = await UpdateScoreAndAdvanceAsync(actorId, match.Id, request.Score!, isAdmin);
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
                match.TournamentId);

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
