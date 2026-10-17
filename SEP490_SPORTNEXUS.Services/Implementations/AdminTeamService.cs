using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class AdminTeamService : IAdminTeamService
    {
        // Mốc "tháng hiện tại" tính theo giờ Việt Nam
        private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        private readonly ILogger<AdminTeamService> _logger;

        public AdminTeamService(ApplicationDbContext context, INotificationService notificationService, ILogger<AdminTeamService> logger)
        {
            _context = context;
            _notificationService = notificationService;
            _logger = logger;
        }

        /// <summary>Lượt đăng ký giải chưa kết thúc (OPEN / IN_PROGRESS) và chưa được hoàn tiền của đội</summary>
        private IQueryable<int> ActiveTournamentCount(Guid teamId) =>
            _context.TournamentParticipants
                .Where(p => p.TeamId == teamId && !p.IsDeleted && p.PaymentStatus != PaymentStatus.REFUNDED
                    && !p.Tournament.IsDeleted && p.Tournament.Status != TournamentStatus.FINISHED && p.Tournament.Status != TournamentStatus.CANCELLED)
                .Select(p => 1);

        public async Task<ApiResponse<PagedResponse<AdminTeamListItemResponse>?>> GetTeamsAsync(AdminTeamFilterRequest filter)
        {
            var status = (filter.Status ?? "all").Trim().ToLowerInvariant();
            if (status is not ("all" or "active" or "locked" or "disbanded"))
                return Fail<PagedResponse<AdminTeamListItemResponse>?>(400, "status chỉ nhận: all, active, locked, disbanded.");

            int page = filter.Page < 1 ? 1 : filter.Page;
            int pageSize = filter.PageSize < 1 ? 20 : Math.Min(filter.PageSize, 100);

            var query = _context.Teams.AsNoTracking().AsQueryable();
            query = status switch
            {
                "active" => query.Where(t => !t.IsDeleted && !t.IsLocked),
                "locked" => query.Where(t => !t.IsDeleted && t.IsLocked),
                "disbanded" => query.Where(t => t.IsDeleted),
                _ => query
            };
            if (filter.CaptainId.HasValue) query = query.Where(t => t.CreatedById == filter.CaptainId.Value);
            if (!string.IsNullOrWhiteSpace(filter.Keyword))
            {
                var pattern = $"%{filter.Keyword.Trim()}%";
                query = query.Where(t => EF.Functions.ILike(t.Name, pattern)
                    || EF.Functions.ILike(t.CreatedBy.FullName, pattern)
                    || t.CreatedBy.Phone.Contains(filter.Keyword.Trim()));
            }

            int total = await query.CountAsync();
            var items = await query
                .OrderByDescending(t => t.CreateAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(t => new AdminTeamListItemResponse
                {
                    Id = t.Id,
                    Name = t.Name,
                    Description = t.Description,
                    LogoUrl = t.LogoUrl,
                    CaptainId = t.CreatedById,
                    CaptainName = t.CreatedBy.FullName,
                    CaptainPhone = t.CreatedBy.Phone,
                    TotalMembers = t.Members.Count(m => !m.IsDeleted),
                    CreateAt = t.CreateAt,
                    IsLocked = t.IsLocked,
                    LockedReason = t.LockedReason,
                    LockedAt = t.LockedAt,
                    IsDisbanded = t.IsDeleted,
                    ActiveTournamentCount = _context.TournamentParticipants.Count(p => p.TeamId == t.Id && !p.IsDeleted
                        && p.PaymentStatus != PaymentStatus.REFUNDED && !p.Tournament.IsDeleted && p.Tournament.Status != TournamentStatus.FINISHED && p.Tournament.Status != TournamentStatus.CANCELLED),
                    TotalTournaments = _context.TournamentParticipants.Count(p => p.TeamId == t.Id && !p.IsDeleted)
                })
                .ToListAsync();

            return new ApiResponse<PagedResponse<AdminTeamListItemResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Không có đội nào phù hợp" : "Success",
                Data = new PagedResponse<AdminTeamListItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<AdminTeamDetailResponse?>> GetTeamDetailAsync(Guid teamId)
        {
            // Admin xem được cả đội đã giải tán
            var data = await _context.Teams.AsNoTracking()
                .Where(t => t.Id == teamId)
                .Select(t => new AdminTeamDetailResponse
                {
                    Id = t.Id,
                    Name = t.Name,
                    Description = t.Description,
                    LogoUrl = t.LogoUrl,
                    CaptainId = t.CreatedById,
                    CaptainName = t.CreatedBy.FullName,
                    CaptainPhone = t.CreatedBy.Phone,
                    CaptainEmail = t.CreatedBy.Email,
                    TotalMembers = t.Members.Count(m => !m.IsDeleted),
                    CreateAt = t.CreateAt,
                    ModifiedAt = t.ModifiedAt,
                    IsLocked = t.IsLocked,
                    LockedReason = t.LockedReason,
                    LockedAt = t.LockedAt,
                    LockedById = t.LockedById,
                    LockedByName = _context.Accounts.Where(a => a.Id == t.LockedById).Select(a => a.FullName).FirstOrDefault(),
                    IsDisbanded = t.IsDeleted,
                    PendingInvitations = _context.TeamInvitations.Count(i => i.TeamId == t.Id && i.Status == TeamInvitationStatus.PENDING && i.ExpiresAt > DateTimeOffset.UtcNow),
                    Members = t.Members.Where(m => !m.IsDeleted).OrderBy(m => m.JoinedAt).Select(m => new TeamMemberResponse
                    {
                        AccountId = m.AccountId,
                        FullName = m.Account.FullName,
                        Phone = m.Account.Phone,
                        AvatarUrl = m.Account.AvatarUrl,
                        JoinedAt = m.JoinedAt
                    }).ToList()
                })
                .FirstOrDefaultAsync();

            if (data == null) return Fail<AdminTeamDetailResponse?>(404, "Đội không tồn tại.");

            data.Tournaments = await _context.TournamentParticipants.AsNoTracking()
                .Where(p => p.TeamId == teamId && !p.IsDeleted && !p.Tournament.IsDeleted)
                .OrderByDescending(p => p.Tournament.Status == TournamentStatus.OPEN || p.Tournament.Status == TournamentStatus.IN_PROGRESS)
                .ThenBy(p => p.Tournament.Name)
                .Select(p => new TeamTournamentHistoryResponse
                {
                    ParticipantId = p.Id,
                    TournamentId = p.TournamentId,
                    TournamentName = p.Tournament.Name,
                    ParentTournamentId = p.Tournament.ParentTournamentId,
                    ParentTournamentName = p.Tournament.ParentTournament != null ? p.Tournament.ParentTournament.Name : null,
                    FacilityId = p.Tournament.FacilityId,
                    FacilityName = p.Tournament.Facility.Name,
                    TournamentStatus = p.Tournament.Status.ToString(),
                    PaymentStatus = p.PaymentStatus.ToString(),
                    IsCheckedIn = p.IsCheckedIn,
                    EntryFee = p.Tournament.EntryFee
                })
                .ToListAsync();
            data.TotalTournaments = data.Tournaments.Count;
            data.ActiveTournamentCount = data.Tournaments.Count(t => t.TournamentStatus != nameof(TournamentStatus.FINISHED) && t.TournamentStatus != nameof(TournamentStatus.CANCELLED) && t.PaymentStatus != nameof(PaymentStatus.REFUNDED));

            return new ApiResponse<AdminTeamDetailResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<AdminTeamStatisticsResponse?>> GetStatisticsAsync()
        {
            var nowVn = DateTimeOffset.UtcNow.ToOffset(VietnamOffset);
            var monthStartUtc = new DateTimeOffset(nowVn.Year, nowVn.Month, 1, 0, 0, 0, VietnamOffset).ToUniversalTime();

            var teams = _context.Teams.AsNoTracking();
            var alive = teams.Where(t => !t.IsDeleted);

            int total = await alive.CountAsync();
            int locked = await alive.CountAsync(t => t.IsLocked);
            int disbanded = await teams.CountAsync(t => t.IsDeleted);
            int newThisMonth = await teams.CountAsync(t => t.CreateAt >= monthStartUtc);
            int inActiveTournaments = await _context.TournamentParticipants
                .Where(p => p.TeamId != null && !p.IsDeleted && !p.Team!.IsDeleted && p.PaymentStatus != PaymentStatus.REFUNDED
                    && !p.Tournament.IsDeleted && p.Tournament.Status != TournamentStatus.FINISHED && p.Tournament.Status != TournamentStatus.CANCELLED)
                .Select(p => p.TeamId)
                .Distinct()
                .CountAsync();
            int totalMembers = await _context.TeamMembers.CountAsync(m => !m.IsDeleted && !m.Team.IsDeleted);

            var data = new AdminTeamStatisticsResponse
            {
                TotalTeams = total,
                ActiveTeams = total - locked,
                LockedTeams = locked,
                DisbandedTeams = disbanded,
                NewTeamsThisMonth = newThisMonth,
                TeamsInActiveTournaments = inActiveTournaments,
                AverageMembersPerTeam = total == 0 ? 0 : Math.Round(totalMembers / (double)total, 1)
            };
            return new ApiResponse<AdminTeamStatisticsResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<AdminTeamDetailResponse?>> LockTeamAsync(Guid adminId, Guid teamId, LockTeamRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Reason))
                return Fail<AdminTeamDetailResponse?>(400, "Vui lòng nhập lý do khóa đội.");

            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null) return Fail<AdminTeamDetailResponse?>(404, "Đội không tồn tại hoặc đã giải tán.");
            if (team.IsLocked) return Fail<AdminTeamDetailResponse?>(409, "Đội này đã bị khóa trước đó.");

            team.IsLocked = true;
            team.LockedReason = request!.Reason.Trim();
            team.LockedAt = DateTimeOffset.UtcNow;
            team.LockedById = adminId;
            team.ModifiedAt = DateTimeOffset.UtcNow;

            // Đội bị khóa không nhận thêm thành viên: hủy các lời mời đang chờ
            var pending = await _context.TeamInvitations.Where(i => i.TeamId == teamId && i.Status == TeamInvitationStatus.PENDING).ToListAsync();
            foreach (var inv in pending)
            {
                inv.Status = TeamInvitationStatus.CANCELLED;
                inv.RespondedAt = DateTimeOffset.UtcNow;
            }
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(team.CreatedById, "Đội của bạn đã bị khóa",
                $"Đội \"{team.Name}\" đã bị Quản trị viên khóa. Lý do: {team.LockedReason}. Đội không thể đăng ký giải, mời thành viên hoặc sửa thông tin cho tới khi được mở khóa.", NotificationReferenceTypes.Team, team.Id);

            var res = await GetTeamDetailAsync(teamId);
            res.Message = pending.Count > 0 ? $"Đã khóa đội và hủy {pending.Count} lời mời đang chờ." : "Đã khóa đội.";
            return res;
        }

        public async Task<ApiResponse<AdminTeamDetailResponse?>> UnlockTeamAsync(Guid teamId)
        {
            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null) return Fail<AdminTeamDetailResponse?>(404, "Đội không tồn tại hoặc đã giải tán.");
            if (!team.IsLocked) return Fail<AdminTeamDetailResponse?>(409, "Đội này không bị khóa.");

            team.IsLocked = false;
            team.LockedReason = null;
            team.LockedAt = null;
            team.LockedById = null;
            team.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(team.CreatedById, "Đội của bạn đã được mở khóa", $"Đội \"{team.Name}\" đã được Quản trị viên mở khóa và hoạt động bình thường trở lại.", NotificationReferenceTypes.Team, team.Id);

            var res = await GetTeamDetailAsync(teamId);
            res.Message = "Đã mở khóa đội.";
            return res;
        }

        public async Task<ApiResponse<object?>> DisbandTeamAsync(Guid teamId, AdminDisbandTeamRequest? request)
        {
            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null) return Fail<object?>(404, "Đội không tồn tại hoặc đã giải tán.");

            // Giải tán khi đội còn trong giải chưa kết thúc sẽ làm hỏng nhánh đấu / check-in
            if (await ActiveTournamentCount(teamId).AnyAsync())
                return Fail<object?>(400, "Đội đang tham gia giải đấu chưa kết thúc, không thể giải tán. Hãy khóa đội và loại đội khỏi giải trước.");

            var members = await _context.TeamMembers.Where(m => m.TeamId == teamId && !m.IsDeleted).ToListAsync();
            var pending = await _context.TeamInvitations.Where(i => i.TeamId == teamId && i.Status == TeamInvitationStatus.PENDING).ToListAsync();

            team.IsDeleted = true;
            team.ModifiedAt = DateTimeOffset.UtcNow;
            foreach (var m in members) m.IsDeleted = true;
            foreach (var inv in pending)
            {
                inv.Status = TeamInvitationStatus.CANCELLED;
                inv.RespondedAt = DateTimeOffset.UtcNow;
            }
            await _context.SaveChangesAsync();

            var reason = string.IsNullOrWhiteSpace(request?.Reason) ? "" : $" Lý do: {request!.Reason!.Trim()}";
            foreach (var m in members)
                await NotifySafelyAsync(m.AccountId, "Đội đã bị giải tán", $"Đội \"{team.Name}\" đã bị Quản trị viên giải tán.{reason}", NotificationReferenceTypes.Team, team.Id);

            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã giải tán đội." };
        }

        private async Task NotifySafelyAsync(Guid userId, string title, string body, string? referenceType = null, Guid? referenceId = null)
        {
            // Thông báo là phụ: lỗi gửi thông báo không làm hỏng thao tác quản trị
            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, title, body, "TEAM_MODERATION", referenceType, referenceId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send team moderation notification failed for user {UserId}", userId);
            }
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
