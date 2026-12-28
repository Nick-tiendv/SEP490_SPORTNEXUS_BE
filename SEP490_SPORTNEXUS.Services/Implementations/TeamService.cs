using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class TeamService : ITeamService
    {
        private static int InvitationExpiryDays => RuntimeSettings.Int(SettingKeys.TeamInvitationExpiryDays);
        private const long MaxLogoBytes = 5 * 1024 * 1024;
        private static readonly string[] AllowedImageTypes = { "image/jpeg", "image/png", "image/webp" };

        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        private readonly IFileStorageService _fileStorage;
        private readonly ILogger<TeamService> _logger;

        public TeamService(ApplicationDbContext context, INotificationService notificationService, IFileStorageService fileStorage, ILogger<TeamService> logger)
        {
            _context = context;
            _notificationService = notificationService;
            _fileStorage = fileStorage;
            _logger = logger;
        }

        public async Task<ApiResponse<TeamResponse>> CreateTeamAsync(Guid creatorUserId, CreateTeamRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
                return new ApiResponse<TeamResponse> { StatusCode = 400, Message = "Tên đội không được để trống." };
            var sportError = await ValidateTeamSportAsync(request.SportCategoryId);
            if (sportError != null) return new ApiResponse<TeamResponse> { StatusCode = 400, Message = sportError };
            if (!IsValidLogoUrl(request.LogoUrl))
                return new ApiResponse<TeamResponse> { StatusCode = 400, Message = InvalidLogoUrlMessage };

            var creator = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == creatorUserId && !a.IsDeleted);
            if (creator == null)
                return new ApiResponse<TeamResponse> { StatusCode = 404, Message = "Người dùng không tồn tại." };
            if (creator.RoleId != RoleIds.Player)
                return new ApiResponse<TeamResponse> { StatusCode = 403, Message = "Chỉ tài khoản người chơi mới tạo được đội." };
            // Elo đội khởi đầu = trung bình Elo cá nhân thành viên: người tạo phải có Elo môn này (đã làm khảo sát toàn diện)
            if ((await SportRatingHelper.MissingPersonalAsync(_context, new[] { creatorUserId }, request.SportCategoryId)).Count > 0)
                return new ApiResponse<TeamResponse> { StatusCode = 403, Message = "Bạn chưa có Elo môn này. " + SportRatingHelper.MissingRatingMessage }
                    .WithError(ErrorCodes.RatingRequired, new { sportCategoryId = request.SportCategoryId, missingUserIds = new[] { creatorUserId } });

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var team = new Team
                {
                    Id = Guid.NewGuid(),
                    Name = request.Name.Trim(),
                    Description = request.Description,
                    LogoUrl = string.IsNullOrWhiteSpace(request.LogoUrl) ? null : request.LogoUrl.Trim(),
                    SportCategoryId = request.SportCategoryId,
                    CreatedById = creatorUserId,
                    CreateAt = DateTimeOffset.UtcNow
                };
                _context.Teams.Add(team);

                // Đội trưởng mặc định là thành viên đầu tiên
                _context.TeamMembers.Add(new TeamMember
                {
                    Id = Guid.NewGuid(),
                    TeamId = team.Id,
                    AccountId = creatorUserId,
                    JoinedAt = DateTimeOffset.UtcNow
                });

                // Người trong danh sách nhận LỜI MỜI (phải chấp nhận mới vào đội), không bị thêm thẳng. Chỉ mời tài khoản người chơi
                var requestedIds = new HashSet<Guid>(request.MemberAccountIds ?? new List<Guid>());
                var cleanPhones = (request.MemberPhones ?? new List<string>())
                    .Select(p => Helpers.AccountRules.NormalizePhone(p))
                    .Where(p => p.Length > 0)
                    .Distinct()
                    .ToList();

                var found = await _context.Accounts
                    .Where(a => !a.IsDeleted && a.IsActive && a.Id != creatorUserId && a.RoleId == RoleIds.Player
                        && (requestedIds.Contains(a.Id) || cleanPhones.Contains(a.Phone)))
                    .Select(a => new { a.Id, a.Phone })
                    .ToListAsync();
                var inviteeIds = found.Select(a => a.Id).ToList();

                // Đội trưởng chiếm 1 suất; tối đa theo môn (môn vợt 2 người, bóng đá 15, bóng rổ 10)
                int maxMembers = await MaxMembersAsync(request.SportCategoryId);
                if (inviteeIds.Count + 1 > maxMembers)
                {
                    await tx.RollbackAsync();
                    return new ApiResponse<TeamResponse> { StatusCode = 400, Message = $"Đội môn này chỉ được tối đa {maxMembers} thành viên (bao gồm đội trưởng)." };
                }

                var now = DateTimeOffset.UtcNow;
                var invitations = new List<TeamInvitation>();
                foreach (var inviteeId in inviteeIds)
                {
                    invitations.Add(new TeamInvitation
                    {
                        Id = Guid.NewGuid(),
                        TeamId = team.Id,
                        InviteeId = inviteeId,
                        InvitedById = creatorUserId,
                        Status = TeamInvitationStatus.PENDING,
                        CreatedAt = now,
                        ExpiresAt = now.AddDays(InvitationExpiryDays)
                    });
                }
                _context.TeamInvitations.AddRange(invitations);

                await _context.SaveChangesAsync();
                await SportRatingHelper.RecalculateTeamAsync(_context, team.Id);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                // Thông báo trỏ tới lời mời (giống mời lẻ) để FE mở đúng lời mời
                foreach (var inv in invitations)
                    await NotifySafelyAsync(inv.InviteeId, "Lời mời tham gia đội", $"Bạn được mời tham gia đội \"{team.Name}\". Lời mời hết hạn sau {InvitationExpiryDays} ngày.", NotificationReferenceTypes.TeamInvitation, inv.Id);

                // Người được mời chưa có Elo môn của đội phải làm khảo sát môn trước khi chấp nhận
                int missingRating = inviteeIds.Count == 0 ? 0 : (await SportRatingHelper.MissingPersonalAsync(_context, inviteeIds, request.SportCategoryId)).Count;
                string missingRatingNote = missingRating > 0 ? $" {missingRating} người được mời chưa có Elo môn này, cần làm khảo sát môn trước khi chấp nhận." : "";

                // Tài khoản không tìm thấy, bị khóa, không phải người chơi hoặc là chính đội trưởng sẽ bị bỏ qua
                var missingPhones = cleanPhones.Where(ph => found.All(a => a.Phone != ph)).ToList();
                bool hasSkipped = requestedIds.Any(id => found.All(a => a.Id != id)) || missingPhones.Count > 0;
                string skippedPhones = missingPhones.Count > 0 ? $" Không tìm thấy tài khoản hợp lệ với số: {string.Join(", ", missingPhones)}." : "";
                var res = await GetTeamDetailAsync(team.Id, creatorUserId);
                res.StatusCode = 201;
                res.Message = inviteeIds.Count == 0
                    ? (hasSkipped ? "Tạo đội thành công. Không có tài khoản hợp lệ nào để gửi lời mời." + skippedPhones : "Tạo đội thành công.")
                    : $"Tạo đội thành công và đã gửi {inviteeIds.Count} lời mời." + (hasSkipped ? " Một số tài khoản không hợp lệ, bị khóa hoặc không phải người chơi đã được bỏ qua." + skippedPhones : "") + missingRatingNote;
                return res;
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "CreateTeamAsync failed");
                return new ApiResponse<TeamResponse> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        public async Task<ApiResponse<IEnumerable<TeamResponse>>> GetMyTeamsAsync(Guid userId)
        {
            try
            {
                var myTeamIds = await _context.TeamMembers
                    .Where(tm => tm.AccountId == userId && !tm.IsDeleted)
                    .Select(tm => tm.TeamId)
                    .Union(_context.Teams.Where(t => t.CreatedById == userId && !t.IsDeleted).Select(t => t.Id))
                    .Distinct()
                    .ToListAsync();

                var teams = await _context.Teams
                    .Include(t => t.CreatedBy)
                    .Include(t => t.SportCategory)
                    .Include(t => t.Members.Where(m => !m.IsDeleted)).ThenInclude(m => m.Account)
                    .Where(t => myTeamIds.Contains(t.Id) && !t.IsDeleted && !t.IsAutoGenerated)
                    .OrderByDescending(t => t.CreateAt)
                    .ToListAsync();

                var result = teams.Select(t => new TeamResponse
                {
                    Id = t.Id,
                    Name = t.Name,
                    Description = t.Description,
                    LogoUrl = t.LogoUrl,
                    SportCategoryId = t.SportCategoryId,
                    SportName = t.SportCategory?.Name,
                    SkillLevel = t.SkillLevel,
                    CreatedById = t.CreatedById,
                    CreatedByName = t.CreatedBy?.FullName,
                    CreateAt = t.CreateAt,
                    IsAutoGenerated = t.IsAutoGenerated,
                    IsLocked = t.IsLocked,
                    LockedReason = t.LockedReason,
                    Members = t.Members.Select(m => new TeamMemberResponse
                    {
                        AccountId = m.AccountId,
                        FullName = m.Account?.FullName ?? "",
                        Phone = m.Account?.Phone,
                        AvatarUrl = m.Account?.AvatarUrl,
                        JoinedAt = m.JoinedAt
                    }).ToList()
                });

                return new ApiResponse<IEnumerable<TeamResponse>> { StatusCode = 200, Message = "Success", Data = result };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetMyTeamsAsync failed");
                return new ApiResponse<IEnumerable<TeamResponse>> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        /// <summary>Số điện thoại thành viên chỉ hiện cho người trong đội (đội trưởng / thành viên) và Admin</summary>
        private static bool CanSeeTeamContacts(Team team, Guid? viewerId, bool isAdmin) =>
            isAdmin || (viewerId.HasValue && (team.CreatedById == viewerId.Value || team.Members.Any(m => m.AccountId == viewerId.Value && !m.IsDeleted)));

        public async Task<ApiResponse<TeamResponse>> GetTeamDetailAsync(Guid teamId, Guid? viewerId = null, bool isAdmin = false)
        {
            try
            {
                var team = await _context.Teams
                    .Include(t => t.CreatedBy)
                    .Include(t => t.SportCategory)
                    .Include(t => t.Members.Where(m => !m.IsDeleted)).ThenInclude(m => m.Account)
                    .FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);

                if (team == null)
                    return new ApiResponse<TeamResponse> { StatusCode = 404, Message = "Đội không tồn tại." };
                bool seeContacts = CanSeeTeamContacts(team, viewerId, isAdmin);

                var response = new TeamResponse
                {
                    Id = team.Id,
                    Name = team.Name,
                    Description = team.Description,
                    LogoUrl = team.LogoUrl,
                    SportCategoryId = team.SportCategoryId,
                    SportName = team.SportCategory?.Name,
                    SkillLevel = team.SkillLevel,
                    CreatedById = team.CreatedById,
                    CreatedByName = team.CreatedBy?.FullName,
                    CreateAt = team.CreateAt,
                    IsAutoGenerated = team.IsAutoGenerated,
                    IsLocked = team.IsLocked,
                    LockedReason = team.LockedReason,
                    Members = team.Members.Select(m => new TeamMemberResponse
                    {
                        AccountId = m.AccountId,
                        FullName = m.Account?.FullName ?? "",
                        Phone = seeContacts ? m.Account?.Phone : null,
                        AvatarUrl = m.Account?.AvatarUrl,
                        JoinedAt = m.JoinedAt
                    }).ToList()
                };

                return new ApiResponse<TeamResponse> { StatusCode = 200, Message = "Success", Data = response };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetTeamDetailAsync failed");
                return new ApiResponse<TeamResponse> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        public async Task<ApiResponse<IEnumerable<TeamMemberResponse>>> GetTeamMembersAsync(Guid teamId, Guid? viewerId = null, bool isAdmin = false)
        {
            try
            {
                var team = await _context.Teams
                    .Include(t => t.Members.Where(m => !m.IsDeleted)).ThenInclude(m => m.Account)
                    .FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);

                if (team == null)
                    return new ApiResponse<IEnumerable<TeamMemberResponse>> { StatusCode = 404, Message = "Đội không tồn tại." };
                bool seeContacts = CanSeeTeamContacts(team, viewerId, isAdmin);

                var members = team.Members.Select(m => new TeamMemberResponse
                {
                    AccountId = m.AccountId,
                    FullName = m.Account?.FullName ?? "",
                    Phone = seeContacts ? m.Account?.Phone : null,
                    AvatarUrl = m.Account?.AvatarUrl,
                    JoinedAt = m.JoinedAt
                }).ToList();

                return new ApiResponse<IEnumerable<TeamMemberResponse>> { StatusCode = 200, Message = "Success", Data = members };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetTeamMembersAsync failed");
                return new ApiResponse<IEnumerable<TeamMemberResponse>> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        // =========================================================================
        // THÀNH VIÊN
        // =========================================================================

        public async Task<ApiResponse<object?>> RemoveTeamMemberAsync(Guid captainUserId, Guid teamId, Guid accountId)
        {
            // Thành viên tự xóa chính mình = rời đội
            if (captainUserId == accountId)
                return await LeaveTeamAsync(accountId, teamId);

            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null)
                return Fail<object?>(404, "Đội không tồn tại.");

            if (team.CreatedById != captainUserId)
                return Fail<object?>(403, "Chỉ đội trưởng mới có quyền xóa thành viên khỏi đội.");

            if (accountId == team.CreatedById)
                return Fail<object?>(400, "Không thể xóa đội trưởng khỏi đội.");

            var member = await _context.TeamMembers.FirstOrDefaultAsync(m => m.TeamId == teamId && m.AccountId == accountId && !m.IsDeleted);
            if (member == null)
                return Fail<object?>(404, "Thành viên không tồn tại trong đội này.");

            if (await HasActiveTournamentAsync(teamId))
                return Fail<object?>(400, "Đội đang tham gia giải đấu chưa kết thúc, không thể xóa thành viên lúc này.");
            if (await HasOpenTeamLfgAsync(teamId))
                return Fail<object?>(400, OpenTeamLfgMessage("xóa thành viên"));

            member.IsDeleted = true;
            await _context.SaveChangesAsync();
            await RecalculateRatingAsync(teamId);

            await NotifySafelyAsync(accountId, "Bạn đã bị xóa khỏi đội", $"Đội trưởng đã xóa bạn khỏi đội \"{team.Name}\".", NotificationReferenceTypes.Team, team.Id);
            return new ApiResponse<object?> { StatusCode = 200, Message = "Xóa thành viên khỏi đội thành công." };
        }

        public async Task<ApiResponse<object?>> LeaveTeamAsync(Guid userId, Guid teamId)
        {
            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null)
                return Fail<object?>(404, "Đội không tồn tại.");

            if (team.CreatedById == userId)
                return Fail<object?>(400, "Đội trưởng không thể rời đội. Hãy chuyển quyền đội trưởng (PUT /teams/{id}/captain) hoặc giải tán đội.");

            var member = await _context.TeamMembers.FirstOrDefaultAsync(m => m.TeamId == teamId && m.AccountId == userId && !m.IsDeleted);
            if (member == null)
                return Fail<object?>(404, "Bạn không phải là thành viên của đội này.");

            if (await HasActiveTournamentAsync(teamId))
                return Fail<object?>(400, "Đội đang tham gia giải đấu chưa kết thúc, bạn chưa thể rời đội lúc này.");
            if (await HasOpenTeamLfgAsync(teamId))
                return Fail<object?>(400, OpenTeamLfgMessage("rời đội"));

            member.IsDeleted = true;
            await _context.SaveChangesAsync();
            await RecalculateRatingAsync(teamId);

            var leaverName = await _context.Accounts.Where(a => a.Id == userId).Select(a => a.FullName).FirstOrDefaultAsync();
            await NotifySafelyAsync(team.CreatedById, "Thành viên rời đội", $"{leaverName} đã rời khỏi đội \"{team.Name}\".", NotificationReferenceTypes.Team, team.Id);
            return new ApiResponse<object?> { StatusCode = 200, Message = "Bạn đã rời khỏi đội." };
        }

        // =========================================================================
        // QUẢN LÝ ĐỘI (ĐỘI TRƯỞNG)
        // =========================================================================

        /// <summary>Môn của đội phải tồn tại; trả về thông báo lỗi hoặc null</summary>
        /// <summary>Số thành viên tối đa của đội theo môn của đội (SportTeamFormats.MaxTeamMembers)</summary>
        private async Task<int> MaxMembersAsync(Guid? sportCategoryId)
        {
            var sport = sportCategoryId == null ? null : await _context.SportCategories.AsNoTracking().Where(c => c.Id == sportCategoryId)
                .Select(c => new { c.Id, c.ScoringRule, c.Name, c.SportType, c.MaxTeamSize }).FirstOrDefaultAsync();
            if (sport == null) return Helpers.SportTeamFormats.DefaultMaxTeamMembers;
            var sizes = await Helpers.SportTeamFormats.FormatSizesAsync(_context, sport.Id);
            return Helpers.SportTeamFormats.MaxTeamMembers(sport.ScoringRule, sport.Name, sport.SportType, sizes.GetValueOrDefault(sport.Id), sport.MaxTeamSize);
        }

        private async Task<string?> ValidateTeamSportAsync(Guid sportCategoryId)
        {
            if (sportCategoryId == Guid.Empty || !await _context.SportCategories.AnyAsync(c => c.Id == sportCategoryId && !c.IsDeleted))
                return "Vui lòng chọn môn thể thao của đội.";
            return null;
        }

        /// <summary>Đổi thành viên: Elo đội tính lại = trung bình Elo cá nhân thành viên hiện tại (về Elo tạm tính)</summary>
        private async Task RecalculateRatingAsync(Guid teamId)
        {
            await SportRatingHelper.RecalculateTeamAsync(_context, teamId);
            await _context.SaveChangesAsync();
        }

        public async Task<ApiResponse<TeamResponse>> UpdateTeamAsync(Guid captainUserId, Guid teamId, UpdateTeamRequest request)
        {
            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null)
                return Fail<TeamResponse>(404, "Đội không tồn tại.");

            if (team.CreatedById != captainUserId)
                return Fail<TeamResponse>(403, "Chỉ đội trưởng mới có quyền sửa thông tin đội.");

            if (team.IsLocked)
                return Fail<TeamResponse>(403, "Đội đang bị Quản trị viên khóa" + (string.IsNullOrEmpty(team.LockedReason) ? "." : $" (lý do: {team.LockedReason}).") + " Không thể sửa thông tin đội.");

            if (request.Name == null && request.Description == null && request.LogoUrl == null && request.SportCategoryId == null)
                return Fail<TeamResponse>(400, "Vui lòng nhập thông tin cần sửa.");
            if (!IsValidLogoUrl(request.LogoUrl))
                return Fail<TeamResponse>(400, InvalidLogoUrlMessage);

            // Đội cũ chưa khai môn: khai môn 1 lần (Elo đội tính từ Elo cá nhân thành viên). Đội đã có môn thì không đổi được môn
            bool sportDeclared = false;
            if (request.SportCategoryId.HasValue)
            {
                if (team.SportCategoryId.HasValue && request.SportCategoryId != team.SportCategoryId)
                    return Fail<TeamResponse>(400, "Đội đã khai môn, không thể đổi sang môn khác.");
                var sportError = await ValidateTeamSportAsync(request.SportCategoryId.Value);
                if (sportError != null) return Fail<TeamResponse>(400, sportError);
                sportDeclared = !team.SportCategoryId.HasValue;
                team.SportCategoryId = request.SportCategoryId;
            }

            if (request.Name != null)
            {
                if (string.IsNullOrWhiteSpace(request.Name))
                    return Fail<TeamResponse>(400, "Tên đội không được để trống.");
                team.Name = request.Name.Trim();
            }
            if (request.Description != null) team.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            if (request.LogoUrl != null) team.LogoUrl = string.IsNullOrWhiteSpace(request.LogoUrl) ? null : request.LogoUrl.Trim();
            team.ModifiedAt = DateTimeOffset.UtcNow;

            await _context.SaveChangesAsync();
            if (sportDeclared) await RecalculateRatingAsync(teamId);

            var res = await GetTeamDetailAsync(teamId, captainUserId);
            res.Message = "Cập nhật thông tin đội thành công.";
            return res;
        }

        public async Task<ApiResponse<object?>> DisbandTeamAsync(Guid captainUserId, Guid teamId)
        {
            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null)
                return Fail<object?>(404, "Đội không tồn tại.");

            if (team.CreatedById != captainUserId)
                return Fail<object?>(403, "Chỉ đội trưởng mới có quyền giải tán đội.");

            // Đội vi phạm không tự giải tán để "thoát" kiểm duyệt: chỉ Quản trị viên giải tán đội đang bị khóa
            if (team.IsLocked)
                return Fail<object?>(403, "Đội đang bị Quản trị viên khóa" + (string.IsNullOrEmpty(team.LockedReason) ? "." : $" (lý do: {team.LockedReason}).") + " Không thể tự giải tán đội, vui lòng liên hệ Quản trị viên.");

            if (await HasActiveTournamentAsync(teamId))
                return Fail<object?>(400, "Đội đang tham gia giải đấu chưa kết thúc, không thể giải tán. Vui lòng hủy đăng ký giải trước.");
            if (await HasOpenTeamLfgAsync(teamId))
                return Fail<object?>(400, OpenTeamLfgMessage("giải tán đội"));

            var members = await _context.TeamMembers.Where(m => m.TeamId == teamId && !m.IsDeleted).ToListAsync();
            var pendingInvites = await _context.TeamInvitations.Where(i => i.TeamId == teamId && i.Status == TeamInvitationStatus.PENDING).ToListAsync();

            // Xóa mềm để giữ lịch sử giải đấu của đội
            team.IsDeleted = true;
            team.ModifiedAt = DateTimeOffset.UtcNow;
            foreach (var m in members) m.IsDeleted = true;
            foreach (var inv in pendingInvites)
            {
                inv.Status = TeamInvitationStatus.CANCELLED;
                inv.RespondedAt = DateTimeOffset.UtcNow;
            }
            await _context.SaveChangesAsync();

            foreach (var m in members.Where(m => m.AccountId != captainUserId))
                await NotifySafelyAsync(m.AccountId, "Đội đã giải tán", $"Đội \"{team.Name}\" đã được đội trưởng giải tán.", NotificationReferenceTypes.Team, team.Id);

            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã giải tán đội." };
        }

        public async Task<ApiResponse<TeamResponse>> TransferCaptainAsync(Guid captainUserId, Guid teamId, TransferCaptainRequest request)
        {
            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null)
                return Fail<TeamResponse>(404, "Đội không tồn tại.");

            if (team.CreatedById != captainUserId)
                return Fail<TeamResponse>(403, "Chỉ đội trưởng mới có quyền chuyển giao quyền đội trưởng.");

            if (request.NewCaptainId == captainUserId)
                return Fail<TeamResponse>(400, "Bạn đang là đội trưởng của đội này.");

            var isMember = await _context.TeamMembers.AnyAsync(m => m.TeamId == teamId && m.AccountId == request.NewCaptainId && !m.IsDeleted);
            if (!isMember)
                return Fail<TeamResponse>(400, "Người nhận phải là thành viên hiện tại của đội.");

            var newCaptainActive = await _context.Accounts.AnyAsync(a => a.Id == request.NewCaptainId && a.IsActive && !a.IsDeleted);
            if (!newCaptainActive)
                return Fail<TeamResponse>(400, "Tài khoản nhận quyền đội trưởng đã bị khóa hoặc không tồn tại.");

            team.CreatedById = request.NewCaptainId;
            team.ModifiedAt = DateTimeOffset.UtcNow;
            Helpers.AuditTrail.Add(_context, captainUserId, Helpers.AuditTrail.TransferTeamCaptain, "Teams",
                new { TeamId = teamId, CaptainId = captainUserId }, new { TeamId = teamId, CaptainId = request.NewCaptainId });
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(request.NewCaptainId, "Bạn đã trở thành đội trưởng", $"Bạn đã được chuyển giao quyền đội trưởng của đội \"{team.Name}\".", NotificationReferenceTypes.Team, team.Id);
            // Các thành viên còn lại biết đội trưởng mới
            var newCaptainName = await _context.Accounts.Where(a => a.Id == request.NewCaptainId).Select(a => a.FullName).FirstOrDefaultAsync();
            var others = await _context.TeamMembers.Where(m => m.TeamId == teamId && !m.IsDeleted && m.AccountId != request.NewCaptainId && m.AccountId != captainUserId)
                .Select(m => m.AccountId).ToListAsync();
            foreach (var id in others)
                await NotifySafelyAsync(id, "Đội có đội trưởng mới", $"{newCaptainName} là đội trưởng mới của đội \"{team.Name}\".", NotificationReferenceTypes.Team, team.Id);

            var res = await GetTeamDetailAsync(teamId, captainUserId);
            res.Message = "Chuyển quyền đội trưởng thành công.";
            return res;
        }

        public async Task<ApiResponse<TeamResponse>> UploadLogoAsync(Guid captainUserId, Guid teamId, Stream fileStream, string fileName, string contentType, long length)
        {
            if (length <= 0)
                return Fail<TeamResponse>(400, "Vui lòng chọn ảnh để tải lên.");
            if (length > MaxLogoBytes)
                return Fail<TeamResponse>(400, "Logo không được vượt quá 5MB.");
            if (!AllowedImageTypes.Contains(contentType?.ToLowerInvariant()))
                return Fail<TeamResponse>(400, "Chỉ hỗ trợ ảnh định dạng JPG, PNG hoặc WEBP.");

            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null)
                return Fail<TeamResponse>(404, "Đội không tồn tại.");
            if (team.CreatedById != captainUserId)
                return Fail<TeamResponse>(403, "Chỉ đội trưởng mới có quyền đổi logo đội.");
            if (team.IsLocked)
                return Fail<TeamResponse>(403, "Đội đang bị Quản trị viên khóa" + (string.IsNullOrEmpty(team.LockedReason) ? "." : $" (lý do: {team.LockedReason}).") + " Không thể đổi logo.");

            var oldLogo = team.LogoUrl;
            try
            {
                // publicId cố định theo teamId để logo mới ghi đè logo cũ
                team.LogoUrl = await _fileStorage.UploadImageAsync(fileStream, fileName, "sportnexus/team-logos", teamId.ToString());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Upload team logo failed for team {TeamId}", teamId);
                return Fail<TeamResponse>(500, "Tải logo lên thất bại, vui lòng thử lại sau.");
            }
            Helpers.AuditTrail.Add(_context, captainUserId, Helpers.AuditTrail.UpdateTeamLogo, "Teams",
                new { TeamId = teamId, LogoUrl = oldLogo }, new { TeamId = teamId, team.LogoUrl });

            team.ModifiedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            var res = await GetTeamDetailAsync(teamId, captainUserId);
            res.Message = "Cập nhật logo đội thành công.";
            return res;
        }

        // =========================================================================
        // TÌM KIẾM & LỊCH SỬ GIẢI
        // =========================================================================

        public async Task<ApiResponse<PagedResponse<TeamSummaryResponse>?>> SearchTeamsAsync(string? keyword, int page, int pageSize, Guid? sportCategoryId = null, bool excludeLocked = false)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize < 1 ? 10 : Math.Min(pageSize, 50);

            var query = _context.Teams.AsNoTracking().Where(t => !t.IsDeleted && !t.IsAutoGenerated);
            if (sportCategoryId.HasValue) query = query.Where(t => t.SportCategoryId == sportCategoryId.Value);
            if (excludeLocked) query = query.Where(t => !t.IsLocked);
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var pattern = $"%{keyword.Trim()}%";
                query = query.Where(t => EF.Functions.ILike(t.Name, pattern) || EF.Functions.ILike(t.CreatedBy.FullName, pattern));
            }

            int total = await query.CountAsync();
            var items = await query
                .OrderByDescending(t => t.CreateAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(t => new TeamSummaryResponse
                {
                    Id = t.Id,
                    Name = t.Name,
                    Description = t.Description,
                    LogoUrl = t.LogoUrl,
                    CaptainId = t.CreatedById,
                    CaptainName = t.CreatedBy.FullName,
                    SportCategoryId = t.SportCategoryId,
                    SportName = t.SportCategory != null ? t.SportCategory.Name : null,
                    TotalMembers = t.Members.Count(m => !m.IsDeleted),
                    CreateAt = t.CreateAt,
                    IsLocked = t.IsLocked
                })
                .ToListAsync();

            return new ApiResponse<PagedResponse<TeamSummaryResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Không tìm thấy đội phù hợp" : "Success",
                Data = new PagedResponse<TeamSummaryResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<IEnumerable<TeamTournamentHistoryResponse>>> GetTeamTournamentsAsync(Guid teamId)
        {
            // Đội đã giải tán vẫn xem được lịch sử thi đấu
            var exists = await _context.Teams.AnyAsync(t => t.Id == teamId);
            if (!exists)
                return Fail<IEnumerable<TeamTournamentHistoryResponse>>(404, "Đội không tồn tại.");

            var items = await _context.TournamentParticipants.AsNoTracking()
                .Where(p => p.TeamId == teamId && !p.IsDeleted && !p.Tournament.IsDeleted)
                .OrderByDescending(p => p.Tournament.Status == TournamentStatus.OPEN || p.Tournament.Status == TournamentStatus.IN_PROGRESS)
                .ThenBy(p => p.Tournament.Name)
                .Select(p => new TeamTournamentHistoryResponse
                {
                    ParticipantId = p.Id,
                    TournamentId = p.TournamentId,
                    TournamentName = p.Tournament.Name,
                    FacilityId = p.Tournament.FacilityId,
                    FacilityName = p.Tournament.Facility.Name,
                    TournamentStatus = p.Tournament.Status.ToString(),
                    PaymentStatus = p.PaymentStatus.ToString(),
                    IsCheckedIn = p.IsCheckedIn,
                    EntryFee = p.Tournament.EntryFee
                })
                .ToListAsync();
            // Đội đăng ký 1 bảng có 1 dòng cho mỗi thành viên: chỉ trả 1 dòng / bảng đấu
            items = items.GroupBy(i => i.TournamentId).Select(g => g.First()).ToList();

            return new ApiResponse<IEnumerable<TeamTournamentHistoryResponse>>
            {
                StatusCode = 200,
                Message = items.Count == 0 ? "Đội chưa tham gia giải đấu nào" : "Success",
                Data = items
            };
        }

        // =========================================================================
        // LỜI MỜI THAM GIA ĐỘI
        // =========================================================================

        public async Task<ApiResponse<TeamInvitationResponse?>> InviteMemberAsync(Guid captainUserId, Guid teamId, CreateTeamInvitationRequest request)
        {
            var team = await _context.Teams.FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null)
                return Fail<TeamInvitationResponse?>(404, "Đội không tồn tại.");
            if (team.CreatedById != captainUserId)
                return Fail<TeamInvitationResponse?>(403, "Chỉ đội trưởng mới có quyền mời thành viên.");
            if (team.IsLocked)
                return Fail<TeamInvitationResponse?>(403, "Đội đang bị Quản trị viên khóa" + (string.IsNullOrEmpty(team.LockedReason) ? "." : $" (lý do: {team.LockedReason}).") + " Không thể mời thành viên.");
            if (team.IsAutoGenerated)
                return Fail<TeamInvitationResponse?>(400, "Đội ghép cặp tự động của giải không nhận thêm thành viên.");

            var (target, error) = await ResolveAccountAsync(request.AccountId, request.Phone);
            if (error != null) return Fail<TeamInvitationResponse?>(error.Value.StatusCode, error.Value.Message);

            if (target!.Id == captainUserId)
                return Fail<TeamInvitationResponse?>(400, "Bạn không thể tự mời chính mình.");

            if (await _context.TeamMembers.AnyAsync(m => m.TeamId == teamId && m.AccountId == target.Id && !m.IsDeleted))
                return Fail<TeamInvitationResponse?>(400, "Người dùng này đã là thành viên của đội.");

            var now = DateTimeOffset.UtcNow;
            if (await _context.TeamInvitations.AnyAsync(i => i.TeamId == teamId && i.InviteeId == target.Id && i.Status == TeamInvitationStatus.PENDING && i.ExpiresAt > now))
                return Fail<TeamInvitationResponse?>(409, "Người dùng này đang có lời mời chờ phản hồi từ đội.");

            // Thành viên + lời mời đang chờ không vượt quá số người tối đa của môn
            int maxMembers = await MaxMembersAsync(team.SportCategoryId);
            int pending = await _context.TeamInvitations.CountAsync(i => i.TeamId == teamId && i.Status == TeamInvitationStatus.PENDING && i.ExpiresAt > now);
            if (await CountMembersAsync(teamId) >= maxMembers)
                return Fail<TeamInvitationResponse?>(400, $"Đội đã đủ tối đa {maxMembers} thành viên của môn.");
            if (await CountMembersAsync(teamId) + pending >= maxMembers)
                return Fail<TeamInvitationResponse?>(400, $"Đội môn này tối đa {maxMembers} thành viên và đang có {pending} lời mời chờ phản hồi. Hãy thu hồi bớt lời mời trước.");

            var invitation = new TeamInvitation
            {
                Id = Guid.NewGuid(),
                TeamId = teamId,
                InviteeId = target.Id,
                InvitedById = captainUserId,
                Message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim(),
                Status = TeamInvitationStatus.PENDING,
                CreatedAt = now,
                ExpiresAt = now.AddDays(InvitationExpiryDays)
            };
            _context.TeamInvitations.Add(invitation);
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(target.Id, "Lời mời tham gia đội", $"Bạn được mời tham gia đội \"{team.Name}\". Lời mời hết hạn sau {InvitationExpiryDays} ngày.", NotificationReferenceTypes.TeamInvitation, invitation.Id);

            var data = await LoadInvitationAsync(invitation.Id);
            // Cảnh báo sớm cho đội trưởng: người chưa có Elo môn của đội chưa chấp nhận được
            data.InviteeMissingRating = team.SportCategoryId.HasValue
                && (await SportRatingHelper.MissingPersonalAsync(_context, new[] { target.Id }, team.SportCategoryId.Value)).Count > 0;
            return new ApiResponse<TeamInvitationResponse?>
            {
                StatusCode = 201,
                Message = data.InviteeMissingRating == true ? "Đã gửi lời mời. Người này chưa có Elo môn của đội, cần làm khảo sát môn trước khi chấp nhận." : "Đã gửi lời mời.",
                Data = data
            };
        }

        public async Task<ApiResponse<IEnumerable<TeamInvitationResponse>>> GetMyInvitationsAsync(Guid userId, string? status)
        {
            var (filter, error) = ParseStatusFilter(status, defaultPending: true);
            if (error != null) return Fail<IEnumerable<TeamInvitationResponse>>(400, error);

            var query = _context.TeamInvitations.AsNoTracking().Where(i => i.InviteeId == userId && !i.Team.IsDeleted);
            var items = await ApplyStatusFilter(query, filter).OrderByDescending(i => i.CreatedAt).Select(ToInvitationResponse).ToListAsync();
            return new ApiResponse<IEnumerable<TeamInvitationResponse>>
            {
                StatusCode = 200,
                Message = items.Count == 0 ? "Bạn không có lời mời nào" : "Success",
                Data = items
            };
        }

        public async Task<ApiResponse<IEnumerable<TeamInvitationResponse>>> GetTeamInvitationsAsync(Guid captainUserId, Guid teamId, string? status)
        {
            var team = await _context.Teams.AsNoTracking().FirstOrDefaultAsync(t => t.Id == teamId && !t.IsDeleted);
            if (team == null)
                return Fail<IEnumerable<TeamInvitationResponse>>(404, "Đội không tồn tại.");
            if (team.CreatedById != captainUserId)
                return Fail<IEnumerable<TeamInvitationResponse>>(403, "Chỉ đội trưởng mới xem được danh sách lời mời của đội.");

            var (filter, error) = ParseStatusFilter(status, defaultPending: false);
            if (error != null) return Fail<IEnumerable<TeamInvitationResponse>>(400, error);

            var query = _context.TeamInvitations.AsNoTracking().Where(i => i.TeamId == teamId);
            var items = await ApplyStatusFilter(query, filter).OrderByDescending(i => i.CreatedAt).Select(ToInvitationResponse).ToListAsync();
            return new ApiResponse<IEnumerable<TeamInvitationResponse>> { StatusCode = 200, Message = "Success", Data = items };
        }

        public async Task<ApiResponse<TeamResponse>> AcceptInvitationAsync(Guid userId, Guid invitationId)
        {
            var (invitation, error) = await LoadPendingInvitationForInviteeAsync(userId, invitationId);
            if (error != null) return Fail<TeamResponse>(error.Value.StatusCode, error.Value.Message);

            var team = invitation!.Team;
            if (team.IsLocked)
                return Fail<TeamResponse>(403, "Đội đang bị Quản trị viên khóa" + (string.IsNullOrEmpty(team.LockedReason) ? "." : $" (lý do: {team.LockedReason}).") + " Chưa thể tham gia đội lúc này.");
            var inviteeActive = await _context.Accounts.AnyAsync(a => a.Id == userId && a.IsActive && !a.IsDeleted);
            if (!inviteeActive)
                return Fail<TeamResponse>(403, "Tài khoản của bạn đang bị khóa.");

            // Kiểm tra cấp Elo trước (không cần khóa); phần đếm thành viên / ghi dữ liệu chạy trong transaction có khóa dòng đội
            if (team.SportCategoryId.HasValue && (await SportRatingHelper.MissingPersonalAsync(_context, new[] { userId }, team.SportCategoryId.Value)).Count > 0
                && !await _context.TeamMembers.AnyAsync(m => m.TeamId == team.Id && m.AccountId == userId && !m.IsDeleted))
                return Fail<TeamResponse>(403, "Bạn chưa có Elo môn của đội. " + SportRatingHelper.MissingRatingMessage)
                    .WithError(ErrorCodes.RatingRequired, new { sportCategoryId = team.SportCategoryId.Value, missingUserIds = new[] { userId } });

            await using var tx = await _context.Database.BeginTransactionAsync();
            bool alreadyMember;
            try
            {
                // Khóa dòng đội: 2 lời mời chấp nhận cùng lúc phải chờ nhau, không vượt giới hạn thành viên
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Teams\" WHERE \"Id\" = {team.Id} FOR UPDATE");
                // Đọc lại lời mời sau khi khóa: lần bấm thứ 2 thấy lời mời đã được xử lý
                var status = await _context.TeamInvitations.Where(i => i.Id == invitation.Id).Select(i => i.Status).FirstAsync();
                if (status != TeamInvitationStatus.PENDING)
                {
                    await tx.RollbackAsync();
                    return Fail<TeamResponse>(409, "Lời mời này đã được xử lý trước đó.");
                }

                var now = DateTimeOffset.UtcNow;
                alreadyMember = await _context.TeamMembers.AnyAsync(m => m.TeamId == team.Id && m.AccountId == userId && !m.IsDeleted);
                if (!alreadyMember)
                {
                    int maxMembers = await MaxMembersAsync(team.SportCategoryId);
                    if (await CountMembersAsync(team.Id) >= maxMembers)
                    {
                        await tx.RollbackAsync();
                        return Fail<TeamResponse>(400, $"Đội đã đủ tối đa {maxMembers} thành viên của môn.");
                    }
                    // Đổi thành viên làm Elo đội tính lại: không cho vào đội khi đội đang thi đấu giải
                    if (await HasActiveTournamentAsync(team.Id))
                    {
                        await tx.RollbackAsync();
                        return Fail<TeamResponse>(400, "Đội đang tham gia giải đấu chưa kết thúc, chưa thể nhận thêm thành viên.");
                    }

                    _context.TeamMembers.Add(new TeamMember { Id = Guid.NewGuid(), TeamId = team.Id, AccountId = userId, JoinedAt = now });
                }

                invitation.Status = TeamInvitationStatus.ACCEPTED;
                invitation.RespondedAt = now;
                await _context.SaveChangesAsync();
                if (!alreadyMember) await RecalculateRatingAsync(team.Id);
                await tx.CommitAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
            {
                // Chặn cuối ở DB (unique index thành viên đang hoạt động)
                await tx.RollbackAsync();
                return Fail<TeamResponse>(409, "Bạn đã là thành viên của đội này.");
            }

            var inviteeName = await _context.Accounts.Where(a => a.Id == userId).Select(a => a.FullName).FirstOrDefaultAsync();
            await NotifySafelyAsync(team.CreatedById, "Lời mời đã được chấp nhận", $"{inviteeName} đã tham gia đội \"{team.Name}\".", NotificationReferenceTypes.Team, team.Id);

            var res = await GetTeamDetailAsync(team.Id, userId);
            res.Message = $"Bạn đã tham gia đội \"{team.Name}\".";
            return res;
        }

        public async Task<ApiResponse<object?>> DeclineInvitationAsync(Guid userId, Guid invitationId)
        {
            var (invitation, error) = await LoadPendingInvitationForInviteeAsync(userId, invitationId);
            if (error != null) return Fail<object?>(error.Value.StatusCode, error.Value.Message);

            invitation!.Status = TeamInvitationStatus.DECLINED;
            invitation.RespondedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            var inviteeName = await _context.Accounts.Where(a => a.Id == userId).Select(a => a.FullName).FirstOrDefaultAsync();
            await NotifySafelyAsync(invitation.Team.CreatedById, "Lời mời bị từ chối", $"{inviteeName} đã từ chối lời mời vào đội \"{invitation.Team.Name}\".", NotificationReferenceTypes.Team, invitation.Team.Id);

            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã từ chối lời mời." };
        }

        public async Task<ApiResponse<object?>> CancelInvitationAsync(Guid captainUserId, Guid invitationId)
        {
            var invitation = await _context.TeamInvitations.Include(i => i.Team).FirstOrDefaultAsync(i => i.Id == invitationId && !i.Team.IsDeleted);
            if (invitation == null)
                return Fail<object?>(404, "Không tìm thấy lời mời.");
            if (invitation.Team.CreatedById != captainUserId)
                return Fail<object?>(403, "Chỉ đội trưởng mới có quyền hủy lời mời.");
            if (invitation.Status != TeamInvitationStatus.PENDING)
                return Fail<object?>(400, "Chỉ hủy được lời mời đang chờ phản hồi.");

            invitation.Status = TeamInvitationStatus.CANCELLED;
            invitation.RespondedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã hủy lời mời." };
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        /// <summary>Đội có đăng ký giải chưa kết thúc (OPEN / IN_PROGRESS) và chưa được hoàn tiền</summary>
        private Task<bool> HasActiveTournamentAsync(Guid teamId) =>
            _context.TournamentParticipants.AnyAsync(p => p.TeamId == teamId && !p.IsDeleted
                && p.PaymentStatus != PaymentStatus.REFUNDED
                && !p.Tournament.IsDeleted
                && p.Tournament.Status != TournamentStatus.FINISHED && p.Tournament.Status != TournamentStatus.CANCELLED);

        /// <summary>Đội đang làm chủ một kèo đội (Team vs Team) còn chờ đội nhận, chưa diễn ra: đổi người sẽ làm kèo không nhận được</summary>
        private Task<bool> HasOpenTeamLfgAsync(Guid teamId)
        {
            var now = DateTimeOffset.UtcNow;
            return _context.LfgCards.AnyAsync(c => c.HostTeamId == teamId && !c.IsDeleted
                && c.Status == LfgCardStatus.PENDING && c.Booking.CourtSlot.StartTime > now);
        }

        private static string OpenTeamLfgMessage(string action) =>
            $"Đội đang có kèo đội chờ đội khác nhận, chưa thể {action}. Hãy hủy kèo đội trước.";

        private const string InvalidLogoUrlMessage = "Link logo không hợp lệ (phải là link http/https). Nên dùng chức năng tải logo lên.";

        /// <summary>Logo URL (tùy chọn) phải là link http/https tuyệt đối; null / rỗng là hợp lệ</summary>
        private static bool IsValidLogoUrl(string? url) =>
            string.IsNullOrWhiteSpace(url)
            || (Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps));

        private Task<int> CountMembersAsync(Guid teamId) =>
            _context.TeamMembers.CountAsync(m => m.TeamId == teamId && !m.IsDeleted);

        /// <summary>Tìm tài khoản theo Id hoặc SĐT; chặn tài khoản không tồn tại hoặc bị khóa</summary>
        private async Task<(Account? Account, (int StatusCode, string Message)? Error)> ResolveAccountAsync(Guid? accountId, string? phone)
        {
            Account? account = null;
            if (accountId.HasValue)
            {
                account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == accountId.Value && !a.IsDeleted);
                if (account == null) return (null, (404, "Không tìm thấy tài khoản."));
            }
            else if (!string.IsNullOrWhiteSpace(phone))
            {
                var cleanPhone = Helpers.AccountRules.NormalizePhone(phone);
                account = await _context.Accounts.FirstOrDefaultAsync(a => a.Phone == cleanPhone && !a.IsDeleted);
                if (account == null) return (null, (404, $"Không tìm thấy tài khoản với số điện thoại '{cleanPhone}'."));
            }
            else
            {
                return (null, (400, "Vui lòng cung cấp AccountId hoặc Phone."));
            }

            if (!account.IsActive)
                return (null, (400, "Tài khoản này đang bị khóa, không thể thêm vào đội."));
            if (account.RoleId != RoleIds.Player)
                return (null, (400, "Chỉ mời được tài khoản người chơi vào đội."));

            return (account, null);
        }

        private async Task<(TeamInvitation? Invitation, (int StatusCode, string Message)? Error)> LoadPendingInvitationForInviteeAsync(Guid userId, Guid invitationId)
        {
            var invitation = await _context.TeamInvitations.Include(i => i.Team).FirstOrDefaultAsync(i => i.Id == invitationId);
            if (invitation == null || invitation.Team.IsDeleted)
                return (null, (404, "Không tìm thấy lời mời hoặc đội đã giải tán."));
            if (invitation.InviteeId != userId)
                return (null, (403, "Lời mời này không dành cho bạn."));
            if (invitation.Status != TeamInvitationStatus.PENDING)
                return (null, (400, "Lời mời này đã được xử lý trước đó."));
            if (invitation.ExpiresAt <= DateTimeOffset.UtcNow)
                return (null, (400, "Lời mời đã hết hạn."));
            return (invitation, null);
        }

        private Task<TeamInvitationResponse> LoadInvitationAsync(Guid invitationId) =>
            _context.TeamInvitations.AsNoTracking().Where(i => i.Id == invitationId).Select(ToInvitationResponse).FirstAsync();

        /// <summary>EXPIRED là trạng thái suy ra: PENDING nhưng đã quá hạn</summary>
        private static (string? Filter, string? Error) ParseStatusFilter(string? status, bool defaultPending)
        {
            var value = string.IsNullOrWhiteSpace(status) ? (defaultPending ? "PENDING" : "ALL") : status.Trim().ToUpperInvariant();
            return value is "ALL" or "PENDING" or "ACCEPTED" or "DECLINED" or "CANCELLED" or "EXPIRED"
                ? (value, null)
                : (null, "status chỉ nhận: ALL, PENDING, ACCEPTED, DECLINED, CANCELLED, EXPIRED.");
        }

        private static IQueryable<TeamInvitation> ApplyStatusFilter(IQueryable<TeamInvitation> query, string? filter)
        {
            var now = DateTimeOffset.UtcNow;
            return filter switch
            {
                "PENDING" => query.Where(i => i.Status == TeamInvitationStatus.PENDING && i.ExpiresAt > now),
                "EXPIRED" => query.Where(i => i.Status == TeamInvitationStatus.PENDING && i.ExpiresAt <= now),
                "ACCEPTED" => query.Where(i => i.Status == TeamInvitationStatus.ACCEPTED),
                "DECLINED" => query.Where(i => i.Status == TeamInvitationStatus.DECLINED),
                "CANCELLED" => query.Where(i => i.Status == TeamInvitationStatus.CANCELLED),
                _ => query
            };
        }

        private static readonly Expression<Func<TeamInvitation, TeamInvitationResponse>> ToInvitationResponse = i => new TeamInvitationResponse
        {
            Id = i.Id,
            TeamId = i.TeamId,
            TeamName = i.Team.Name,
            TeamLogoUrl = i.Team.LogoUrl,
            InviteeId = i.InviteeId,
            InviteeName = i.Invitee.FullName,
            InviteeAvatarUrl = i.Invitee.AvatarUrl,
            InvitedById = i.InvitedById,
            InvitedByName = i.InvitedBy.FullName,
            Message = i.Message,
            Status = i.Status == TeamInvitationStatus.PENDING && i.ExpiresAt <= DateTimeOffset.UtcNow ? "EXPIRED" : i.Status.ToString(),
            CreatedAt = i.CreatedAt,
            ExpiresAt = i.ExpiresAt,
            RespondedAt = i.RespondedAt
        };

        private async Task NotifySafelyAsync(Guid userId, string title, string body, string? referenceType = null, Guid? referenceId = null)
        {
            // Thông báo là phụ: lỗi gửi thông báo không làm hỏng thao tác chính
            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, title, body, "TEAM", referenceType, referenceId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send team notification failed for user {UserId}", userId);
            }
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
