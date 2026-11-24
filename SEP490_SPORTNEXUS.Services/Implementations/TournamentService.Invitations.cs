using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Giải nội bộ (Purpose = INTERNAL, vd giải công ty): không hiện công khai, Ban tổ chức mời người / đội vào từng bảng đấu.
    /// Người được mời chấp nhận thì đăng ký như tự đăng ký (khảo sát, Elo, số người tối đa, lệ phí giữ trong ví).
    /// Giải giao lưu / thương mại / phát triển: người chơi tự đăng ký, Ban tổ chức không mời và không tự thi đấu.
    /// </summary>
    public partial class TournamentService
    {
        public async Task<ApiResponse<TournamentInvitationResponse?>> InviteAsync(Guid organizerId, Guid tournamentId, AddTournamentParticipantRequest request)
        {
            if (request == null) return InvFail(400, "Dữ liệu không hợp lệ.");
            if (request.Message?.Trim().Length > 500) return InvFail(400, "Lời nhắn tối đa 500 ký tự.");
            var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return InvFail(404, "Bảng đấu không tồn tại.");
            if (!tour.ParentTournamentId.HasValue && await _context.Tournaments.AnyAsync(t => t.ParentTournamentId == tournamentId && !t.IsDeleted))
                return InvFail(400, "Vui lòng mời vào bảng đấu con cụ thể.");
            if (tour.OrganizerId != organizerId) return InvFail(403, "Bạn không có quyền quản lý giải đấu này.");
            if (tour.Purpose != TournamentPurposes.Internal)
                return InvFail(400, "Chỉ giải nội bộ mới mời người tham gia. Giải giao lưu: người chơi tự tìm và đăng ký.");
            if (await IsLockedAsync(tour)) return InvFail(403, "Giải đấu đang bị Quản trị viên tạm khóa.");
            if (tour.ApprovalStatus != TournamentApprovalStatuses.Approved) return InvFail(400, "Giải đấu đang chờ Quản trị viên duyệt, chưa mời được người.");
            if (tour.Status != TournamentStatus.OPEN) return InvFail(400, "Bảng đấu không ở trạng thái mở đăng ký.");
            if (tour.RegistrationDeadline.HasValue && DateTimeOffset.UtcNow > tour.RegistrationDeadline)
                return InvFail(400, $"Đã hết hạn đăng ký ({VietnamTime.Format(tour.RegistrationDeadline.Value)}).");

            Guid inviteeId; Guid? teamId = null; string inviteeLabel;
            if (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS)
            {
                if (!request.TeamId.HasValue) return InvFail(400, "Bảng đấu theo đội: vui lòng chọn đội (teamId) để mời.");
                var team = await _context.Teams.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TeamId.Value && !t.IsDeleted);
                if (team == null) return InvFail(404, "Đội thi đấu không tồn tại.");
                if (team.IsLocked) return InvFail(403, $"Đội '{team.Name}' đang bị Quản trị viên khóa.");
                if (await _context.TournamentParticipants.AnyAsync(p => p.TournamentId == tournamentId && p.TeamId == team.Id && !p.IsDeleted))
                    return InvFail(400, $"Đội '{team.Name}' đã có trong danh sách bảng đấu này.");
                inviteeId = team.CreatedById; teamId = team.Id; inviteeLabel = $"đội '{team.Name}'";
            }
            else
            {
                if (request.TeamId.HasValue) return InvFail(400, "Bảng đấu cá nhân: mời theo người (userId hoặc phone), không chọn đội.");
                var phone = AccountRules.NormalizePhone(request.Phone);
                var user = request.UserId.HasValue
                    ? await _context.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == request.UserId.Value && !a.IsDeleted && a.IsActive)
                    : phone.Length > 0 ? await _context.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Phone == phone && !a.IsDeleted && a.IsActive) : null;
                if (user == null) return InvFail(404, "Không tìm thấy vận động viên (vui lòng cung cấp userId hoặc số điện thoại hợp lệ).");
                if (user.Id == organizerId) return InvFail(400, "Bạn là Ban tổ chức: tự đăng ký thi đấu bằng nút tham gia, không cần mời.");
                if (await _context.TournamentParticipants.AnyAsync(p => p.TournamentId == tournamentId && p.UserId == user.Id && !p.IsDeleted))
                    return InvFail(400, $"Vận động viên '{user.FullName}' đã có trong danh sách bảng đấu này.");
                inviteeId = user.Id; inviteeLabel = user.FullName;
            }

            if (await _context.TournamentInvitations.AnyAsync(i => i.TournamentId == tournamentId && i.InviteeId == inviteeId && i.TeamId == teamId
                    && i.Status == TournamentInvitationStatuses.Pending && !i.IsDeleted))
                return InvFail(409, $"Đã mời {inviteeLabel}, đang chờ phản hồi.");
            if (tour.MaxParticipants > 0 && await CountUnitsAsync(tour) >= tour.MaxParticipants)
                return InvFail(400, "Bảng đấu đã đủ số lượng đăng ký tối đa.");

            var inv = new TournamentInvitation
            {
                Id = Guid.NewGuid(), TournamentId = tournamentId, InviteeId = inviteeId, TeamId = teamId, InvitedById = organizerId,
                Message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim()
            };
            _context.TournamentInvitations.Add(inv);
            await _context.SaveChangesAsync();

            var parentName = tour.ParentTournamentId.HasValue
                ? await _context.Tournaments.Where(t => t.Id == tour.ParentTournamentId.Value).Select(t => t.Name).FirstAsync() : tour.Name;
            await NotifyTournamentAsync(new[] { inviteeId }, "Lời mời tham gia giải nội bộ",
                $"Bạn{(teamId.HasValue ? $" (đội trưởng {inviteeLabel})" : "")} được mời tham gia {parentName} - {tour.Name}"
                + (tour.EntryFee > 0 ? $", lệ phí {tour.EntryFee:N0} Điểm" : "") + ". Vào mục lời mời giải đấu để chấp nhận hoặc từ chối.", tour.Id);

            var data = (await QueryInvitations(i => i.Id == inv.Id).ToListAsync()).First();
            return new ApiResponse<TournamentInvitationResponse?> { StatusCode = 201, Message = $"Đã gửi lời mời tới {inviteeLabel}.", Data = data };
        }

        public async Task<ApiResponse<List<TournamentInvitationResponse>?>> GetInvitationsAsync(Guid organizerId, Guid tournamentId)
        {
            var tour = await _context.Tournaments.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return new() { StatusCode = 404, Message = "Bảng đấu không tồn tại." };
            if (tour.OrganizerId != organizerId) return new() { StatusCode = 403, Message = "Bạn không có quyền quản lý giải đấu này." };
            var data = await QueryInvitations(i => i.TournamentId == tournamentId).OrderByDescending(i => i.CreatedAt).ToListAsync();
            return new() { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<List<TournamentInvitationResponse>?>> GetMyInvitationsAsync(Guid userId, string? status)
        {
            var st = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToUpperInvariant();
            if (st != null && st is not (TournamentInvitationStatuses.Pending or TournamentInvitationStatuses.Accepted
                    or TournamentInvitationStatuses.Declined or TournamentInvitationStatuses.Cancelled))
                return new() { StatusCode = 400, Message = "status chỉ nhận: PENDING, ACCEPTED, DECLINED, CANCELLED." };
            var data = await QueryInvitations(i => i.InviteeId == userId && (st == null || i.Status == st)).OrderByDescending(i => i.CreatedAt).ToListAsync();
            return new() { StatusCode = 200, Message = data.Count == 0 ? "Bạn chưa có lời mời giải đấu nào" : "Success", Data = data };
        }

        public async Task<ApiResponse<object?>> RespondInvitationAsync(Guid userId, Guid invitationId, bool accept)
        {
            var inv = await _context.TournamentInvitations.FirstOrDefaultAsync(i => i.Id == invitationId && !i.IsDeleted);
            if (inv == null || inv.InviteeId != userId) return new() { StatusCode = 404, Message = "Không tìm thấy lời mời." };
            if (inv.Status != TournamentInvitationStatuses.Pending) return new() { StatusCode = 400, Message = "Lời mời đã được xử lý trước đó." };
            var tourName = await _context.Tournaments.Where(t => t.Id == inv.TournamentId).Select(t => t.Name).FirstAsync();
            var invitee = await _context.Accounts.Where(a => a.Id == userId).Select(a => a.FullName).FirstAsync();

            if (!accept)
            {
                inv.Status = TournamentInvitationStatuses.Declined;
                inv.RespondedAt = DateTimeOffset.UtcNow;
                await _context.SaveChangesAsync();
                await NotifyTournamentAsync(new[] { inv.InvitedById }, "Lời mời giải đấu bị từ chối", $"{invitee} đã từ chối lời mời vào bảng {tourName}.", inv.TournamentId);
                return new() { StatusCode = 200, Message = "Đã từ chối lời mời." };
            }

            // Chấp nhận = đăng ký như bình thường (đủ điều kiện, giữ lệ phí); lỗi thì lời mời vẫn chờ để thử lại
            var res = await RegisterCoreAsync(userId, inv.TournamentId, inv.TeamId, viaInvitation: true);
            if (res.StatusCode is not (200 or 201)) return res;
            inv.Status = TournamentInvitationStatuses.Accepted;
            inv.RespondedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            await NotifyTournamentAsync(new[] { inv.InvitedById }, "Đã nhận lời mời giải đấu", $"{invitee} đã nhận lời mời và đăng ký bảng {tourName}.", inv.TournamentId);
            res.Message = "Đã nhận lời mời. " + res.Message;
            return res;
        }

        public async Task<ApiResponse<object?>> CancelInvitationAsync(Guid organizerId, Guid invitationId)
        {
            var inv = await _context.TournamentInvitations.Include(i => i.Tournament).FirstOrDefaultAsync(i => i.Id == invitationId && !i.IsDeleted);
            if (inv == null) return new() { StatusCode = 404, Message = "Không tìm thấy lời mời." };
            if (inv.Tournament.OrganizerId != organizerId) return new() { StatusCode = 403, Message = "Bạn không có quyền quản lý giải đấu này." };
            if (inv.Status != TournamentInvitationStatuses.Pending) return new() { StatusCode = 400, Message = "Chỉ thu hồi được lời mời đang chờ phản hồi." };
            inv.Status = TournamentInvitationStatuses.Cancelled;
            inv.RespondedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();
            return new() { StatusCode = 200, Message = "Đã thu hồi lời mời." };
        }

        /// <summary>Số suất đã đăng ký: bảng đội tính theo đội, bảng khác tính theo người</summary>
        private Task<int> CountUnitsAsync(Tournament tour) =>
            tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS
                ? _context.TournamentParticipants.Where(p => p.TournamentId == tour.Id && !p.IsDeleted).Select(p => p.TeamId ?? p.Id).Distinct().CountAsync()
                : _context.TournamentParticipants.CountAsync(p => p.TournamentId == tour.Id && !p.IsDeleted);

        private IQueryable<TournamentInvitationResponse> QueryInvitations(System.Linq.Expressions.Expression<Func<TournamentInvitation, bool>> filter) =>
            _context.TournamentInvitations.AsNoTracking().Where(i => !i.IsDeleted).Where(filter).Select(i => new TournamentInvitationResponse
            {
                Id = i.Id, TournamentId = i.TournamentId, TournamentName = i.Tournament.Name,
                ParentTournamentId = i.Tournament.ParentTournamentId,
                ParentTournamentName = _context.Tournaments.Where(p => p.Id == i.Tournament.ParentTournamentId).Select(p => p.Name).FirstOrDefault(),
                CategoryType = i.Tournament.CategoryType.ToString(), EntryFee = i.Tournament.EntryFee,
                StartDate = i.Tournament.StartDate, RegistrationDeadline = i.Tournament.RegistrationDeadline,
                InviteeId = i.InviteeId, InviteeName = i.Invitee.FullName, TeamId = i.TeamId, TeamName = i.Team != null ? i.Team.Name : null,
                InvitedById = i.InvitedById, InvitedByName = i.InvitedBy.FullName, Message = i.Message, Status = i.Status,
                CreatedAt = i.CreatedAt, RespondedAt = i.RespondedAt
            });

        private static ApiResponse<TournamentInvitationResponse?> InvFail(int status, string message) => new() { StatusCode = status, Message = message };
    }
}
