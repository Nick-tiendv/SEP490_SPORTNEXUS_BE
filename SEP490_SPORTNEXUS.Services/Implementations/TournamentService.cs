using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.MasterData;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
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
    public partial class TournamentService : ITournamentService
    {
        private readonly ApplicationDbContext _context;
        private readonly Microsoft.Extensions.Logging.ILogger<TournamentService> _logger;
        private readonly ITournamentRepository _tourRepo;
        private readonly IBracketMatchRepository _bracketRepo;
        private readonly IWalletRepository _walletRepo;
        private readonly INotificationService _notificationService;

        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;
        private readonly IEmailSender _emailSender;
        private readonly ITournamentLiveNotifier _live;

        public TournamentService(
            ApplicationDbContext context,
            ITournamentRepository tourRepo,
            IBracketMatchRepository bracketRepo,
            IWalletRepository walletRepo,
            INotificationService notificationService,
            Microsoft.Extensions.Logging.ILogger<TournamentService> logger,
            Microsoft.Extensions.Configuration.IConfiguration configuration,
            IEmailSender emailSender,
            ITournamentLiveNotifier live)
        {
            _live = live;
            _configuration = configuration;
            _emailSender = emailSender;
            _notificationService = notificationService;
            _logger = logger;
            _context = context;
            _tourRepo = tourRepo;
            _bracketRepo = bracketRepo;
            _walletRepo = walletRepo;
        }

        #region Helpers

        /// <summary>Người dùng thật đứng sau các suất thi đấu: VĐV đơn hoặc toàn bộ thành viên (kể cả đội trưởng) của đội</summary>
        private async Task<List<Guid>> GetParticipantUserIdsAsync(IEnumerable<Guid> participantIds)
        {
            var ids = participantIds.Distinct().ToList();
            var rows = await _context.TournamentParticipants.AsNoTracking()
                .Where(p => ids.Contains(p.Id) && !p.IsDeleted)
                .Select(p => new
                {
                    p.UserId,
                    CaptainId = p.Team != null ? (Guid?)p.Team.CreatedById : null,
                    Members = p.Team != null ? p.Team.Members.Where(m => !m.IsDeleted).Select(m => m.AccountId).ToList() : new List<Guid>()
                })
                .ToListAsync();
            return rows.SelectMany(r => r.Members.Append(r.UserId ?? Guid.Empty).Append(r.CaptainId ?? Guid.Empty))
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();
        }

        /// <summary>Thông báo nhóm TOURNAMENT trỏ tới giải, kèm id trận khi chỉ nói về 1 trận; lỗi gửi không làm hỏng nghiệp vụ</summary>
        private async Task NotifyTournamentAsync(IEnumerable<Guid> userIds, string title, string body, Guid tournamentId, Guid? matchId = null)
        {
            foreach (var userId in userIds.Distinct())
            {
                try
                {
                    await _notificationService.SendAndLogNotificationAsync(userId, title, body, NotificationTypes.Tournament, NotificationReferenceTypes.Tournament, tournamentId, matchId);
                }
                catch
                {
                    // Thông báo là phụ
                }
            }
        }

        private static string GetCategoryTypeName(TournamentCategoryType type) => type switch
        {
            TournamentCategoryType.SINGLES => "Đấu đơn (Cá nhân)",
            TournamentCategoryType.PREMADE_TEAMS => "Đấu đội / Đôi cố định",
            TournamentCategoryType.RANDOM_DOUBLES => "Đấu đôi bốc thăm ngẫu nhiên",
            _ => type.ToString()
        };

        /// <summary>
        /// Cấp độ giải và điều kiện Elo. Ao làng: không xét Elo. Bán chuyên / Chuyên nghiệp: mặc định Elo ≥ 1200 / 1500 và đã thi đấu
        /// ≥ 3 / 10 trận giải (Admin chỉnh trong cấu hình hệ thống, nhóm ELO), Ban tổ chức ghi đè được. Mục đích phát triển chuyên môn phải từ Bán chuyên trở lên
        /// </summary>
        private static string? ResolveRatingLimits(string tier, string purpose, CreateTournamentRequest request, out int? minRating, out int? maxRating, out int? minMatches)
        {
            minRating = maxRating = minMatches = null;
            if (tier is not (TournamentTiers.Amateur or TournamentTiers.SemiPro or TournamentTiers.Pro))
                return "Cấp độ giải chỉ nhận: AMATEUR, SEMI_PRO, PRO.";
            if (purpose is not (TournamentPurposes.Exchange or TournamentPurposes.Commercial or TournamentPurposes.Development or TournamentPurposes.Internal))
                return "Mục đích tổ chức chỉ nhận: EXCHANGE, COMMERCIAL, DEVELOPMENT, INTERNAL.";
            if (purpose == TournamentPurposes.Development && tier == TournamentTiers.Amateur)
                return "Giải phát triển chuyên môn phải từ cấp Bán chuyên (SEMI_PRO) trở lên.";
            if (tier == TournamentTiers.Amateur) return null;

            minRating = request.MinRating ?? RuntimeSettings.Int(tier == TournamentTiers.Pro ? SettingKeys.EloProMinRating : SettingKeys.EloSemiProMinRating);
            maxRating = request.MaxRating;
            minMatches = request.MinRatedMatches ?? RuntimeSettings.Int(tier == TournamentTiers.Pro ? SettingKeys.EloProMinMatches : SettingKeys.EloSemiProMinMatches);
            if (minRating < 0 || maxRating < 0 || minMatches < 0) return "Điều kiện Elo / số trận không được âm.";
            if (maxRating.HasValue && maxRating < minRating) return "Elo tối đa không được nhỏ hơn Elo tối thiểu.";
            return null;
        }

        /// <summary>
        /// Điều kiện Elo của giải: đăng ký cá nhân (đơn, đôi ngẫu nhiên) xét Elo cá nhân của người đăng ký; đăng ký theo đội xét Elo đội.
        /// Trả về thông báo lỗi hoặc null
        /// </summary>
        private async Task<string?> CheckRatingLimitAsync(Tournament tour, Guid userId, Guid? teamId)
        {
            if (tour.Tier == TournamentTiers.Amateur || (tour.MinRating == null && tour.MaxRating == null && tour.MinRatedMatches == null)) return null;

            var values = await CompetitorRatingsAsync(tour, userId, tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS ? teamId : null);
            string label = values.Label;
            if (values.Count == 0) return null;

            int rating = (int)Math.Round(values.Average(v => v.Rating));
            int matches = values.Min(v => v.Matches);
            bool ok = (tour.MinRating == null || rating >= tour.MinRating) && (tour.MaxRating == null || rating <= tour.MaxRating)
                && (tour.MinRatedMatches == null || matches >= tour.MinRatedMatches);
            if (ok) return null;
            string range = tour.MaxRating.HasValue ? $"từ {tour.MinRating ?? 0} đến {tour.MaxRating}" : $"từ {tour.MinRating ?? 0}";
            return $"Giải yêu cầu {label} {range}" + (tour.MinRatedMatches > 0 ? $" và đã thi đấu ít nhất {tour.MinRatedMatches} trận giải" : "")
                + $". Hiện tại: {rating} ({matches} trận giải).";
        }

        private sealed class RatingValues : List<(int Rating, int Matches)> { public string Label { get; set; } = ""; }

        /// <summary>Elo đại diện cho 1 đấu thủ: đội → Elo đội (chưa có thì = trung bình Elo cá nhân thành viên); cá nhân → Elo cá nhân</summary>
        private async Task<RatingValues> CompetitorRatingsAsync(Tournament tour, Guid userId, Guid? teamId)
        {
            var values = new RatingValues();
            if (teamId.HasValue)
            {
                values.Add(await SportRatingHelper.TeamAsync(_context, teamId.Value, tour.CategoryId));
                values.Label = "Elo đội";
                return values;
            }
            if (userId != Guid.Empty) values.Add(await SportRatingHelper.PersonalAsync(_context, userId, tour.CategoryId));
            values.Label = "Elo cá nhân";
            return values;
        }

        private static string GetRegistrationGuide(TournamentCategoryType type) => type switch
        {
            TournamentCategoryType.SINGLES => "Đăng ký cá nhân (không cần chọn đội)",
            TournamentCategoryType.PREMADE_TEAMS => "Bắt buộc đăng ký theo Đội (cần truyền teamId của đội bạn)",
            TournamentCategoryType.RANDOM_DOUBLES => "Đăng ký cá nhân, Ban tổ chức sẽ bốc thăm chia cặp ngẫu nhiên khi chốt danh sách",
            _ => ""
        };

        #endregion

        #region CourtOwner Flow

        public const string OwnerLockedTournamentMessage = "Chủ cơ sở đang bị Quản trị viên khóa, cơ sở tạm ngừng nhận giải đấu mới.";

        public async Task<ApiResponse<object?>> CreateTournamentAsync(Guid ownerId, CreateTournamentRequest request)
        {
            // Validate facility existence and ownership
            var facility = await _context.Facilities.FirstOrDefaultAsync(f => f.Id == request.FacilityId && !f.IsDeleted);
            if (facility == null)
            {
                return new ApiResponse<object?> { StatusCode = 404, Message = "Cơ sở thể thao không tồn tại." };
            }

            // Hồ sơ theo ô (FE mới): điền lại trường cũ để dùng chung các bước kiểm tra điều lệ / hợp đồng bên dưới
            var (documents, documentsError) = TournamentDocuments.Validate(request.Documents);
            if (documentsError != null) return new ApiResponse<object?> { StatusCode = 400, Message = documentsError };
            if (documents != null)
            {
                request.RulesFileUrl = null;
                request.RulesFileUrls = documents.Where(d => d.Type == TournamentDocuments.Rules).Select(d => d.Url).ToList();
                request.ContractFileUrl = documents.FirstOrDefault(d => d.Type == TournamentDocuments.Contract)?.Url;
            }

            // Ban tổ chức hủy giải liên tục bị cấm tạo giải; điểm Fair Play dưới ngưỡng mất quyền tạo giải (Admin không bị giới hạn)
            var organizer = await _context.Accounts.AsNoTracking().Where(a => a.Id == ownerId)
                .Select(a => new { a.RoleId, a.FairPlayScore, a.TournamentBannedUntil }).FirstOrDefaultAsync();
            if (organizer != null && organizer.RoleId != RoleIds.Admin)
            {
                if (organizer.TournamentBannedUntil > DateTimeOffset.UtcNow)
                    return new ApiResponse<object?>
                    {
                        StatusCode = 403,
                        Message = $"Bạn đã hủy giải đấu nhiều lần nên bị cấm tạo giải mới đến {VietnamTime.Format(organizer.TournamentBannedUntil!.Value)}.",
                        Data = new { tournamentBannedUntil = organizer.TournamentBannedUntil }
                    };
                if (organizer.FairPlayScore < FairPlayRules.MinOrganizerScore)
                    return new ApiResponse<object?>
                    {
                        StatusCode = 403,
                        Message = $"Điểm Fair Play của bạn ({organizer.FairPlayScore:0.##}) dưới {FairPlayRules.MinOrganizerScore:0} nên không thể tạo giải đấu mới."
                    };
            }

            // Mọi giải chờ Admin duyệt (PENDING_ADMIN) mới công khai và nhận đăng ký. Ban tổ chức không phải chủ sân
            // thỏa thuận thuê sân với chủ sân bên ngoài app và nộp hợp đồng; Admin giữ các ca đã thỏa thuận rồi duyệt
            bool isFacilityOwner = facility.OwnerId == ownerId;
            string approvalStatus = TournamentApprovalStatuses.PendingAdmin;

            int pendingCount = await _context.Tournaments.CountAsync(t => t.OrganizerId == ownerId && !t.IsDeleted
                && (t.ApprovalStatus == TournamentApprovalStatuses.PendingOwner || t.ApprovalStatus == TournamentApprovalStatuses.PendingAdmin));
            if (pendingCount >= MaxPendingPerOrganizer)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Bạn đang có {pendingCount} giải chờ duyệt (tối đa {MaxPendingPerOrganizer}). Hãy chờ Quản trị viên duyệt hoặc rút bớt yêu cầu trước khi gửi giải mới." };

            // Cơ sở chưa được duyệt hoặc đang bị khóa thì không được tổ chức giải
            if (facility.ApprovalStatus != FacilityApprovalStatuses.Approved || facility.IsLocked)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = facility.IsLocked ? "Cơ sở đang bị khóa, không thể tạo giải đấu." : "Cơ sở chưa được Quản trị viên duyệt, không thể tạo giải đấu." };
            }
            if (facility.IsSuspended)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Cơ sở đang tạm ngưng do có khiếu nại quá {FacilitySuspensionRules.OwnerResponseHours} giờ chưa được chủ sân phản hồi, chưa thể tạo giải đấu." };
            // Chủ sân bị Admin khóa: cơ sở không nhận giải đấu mới
            if (!await _context.Accounts.AnyAsync(a => a.Id == facility.OwnerId && a.IsActive))
                return new ApiResponse<object?> { StatusCode = 400, Message = OwnerLockedTournamentMessage };

            // Người ngoài tổ chức giải (nhận lệ phí): phải đã xác minh danh tính (eKYC) và đủ điểm Fair Play tối thiểu
            if (!isFacilityOwner)
            {
                var hostError = await OrganizerEligibilityErrorAsync(ownerId);
                if (hostError != null) return new ApiResponse<object?> { StatusCode = 403, Message = hostError };
                if (string.IsNullOrWhiteSpace(request.ContractFileUrl))
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng tải lên hợp đồng thuê sân đã ký với chủ sân (contractFileUrl). Hợp đồng là bằng chứng chủ sân đồng ý; tiền thuê sân được tạm giữ và thanh toán trong ứng dụng theo giá các ca đã chọn, không trả thêm ngoài ứng dụng." };
            }
            var contractError = ValidateContractFile(request.ContractFileUrl);
            if (contractError != null) return new ApiResponse<object?> { StatusCode = 400, Message = contractError };
            var contractFileUrl = string.IsNullOrWhiteSpace(request.ContractFileUrl) ? null : request.ContractFileUrl.Trim();

            // Luật theo môn: môn đồng đội chỉ thi đấu theo đội; môn vợt thi đấu đơn (cá nhân) hoặc đôi (đội 2 người)
            var sport = await _context.SportCategories.AsNoTracking().Where(c => c.Id == request.CategoryId && !c.IsDeleted)
                .Select(c => new { c.Name, c.ScoringRule, c.SportType, c.MinTeamSize, c.MaxTeamSize }).FirstOrDefaultAsync();
            var sportRule = sport == null ? null : SportScoringRules.EffectiveRule(sport.ScoringRule, sport.Name);
            var sportType = sport == null ? null : SportTypes.Effective(sport.SportType, sport.ScoringRule, sport.Name);
            bool teamSport = sportType == SportTypes.Team;
            bool racketSport = sportType == SportTypes.Racket;
            if (teamSport && request.CategoryType != TournamentCategoryType.PREMADE_TEAMS)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"{sport!.Name} là môn đồng đội, chỉ thi đấu theo đội (PREMADE_TEAMS)." };

            // Thể thức thi đấu (Admin cấu hình, Ban tổ chức chỉ chọn): chụp vào giải để luật không đổi khi Admin sửa thể thức sau này
            string? formatJson = null;
            Guid? formatId = null;
            if (sport != null)
            {
                bool teams = request.CategoryType == TournamentCategoryType.PREMADE_TEAMS;
                var formats = await _context.SportFormats.AsNoTracking()
                    .Where(f => f.SportCategoryId == request.CategoryId && !f.IsDeleted && f.IsActive)
                    .OrderByDescending(f => f.IsDefault).ThenBy(f => f.DisplayOrder).ToListAsync();
                SportFormat? format;
                if (request.SportFormatId.HasValue)
                {
                    format = formats.FirstOrDefault(f => f.Id == request.SportFormatId.Value);
                    if (format == null)
                        return new ApiResponse<object?> { StatusCode = 400, Message = $"Thể thức thi đấu không tồn tại, đã ngừng dùng hoặc không thuộc môn {sport.Name}." };
                }
                else
                {
                    // Mặc định: thể thức đầu tiên hợp loại giải (môn vợt: đơn 1 người / đôi 2 người; môn đồng đội: đúng số đá chính nếu đã nhập)
                    format = formats.FirstOrDefault(f => f.PlayersPerSide == null
                        || (racketSport && f.PlayersPerSide == (teams ? 2 : 1))
                        || (teamSport && (request.MinTeamSize == null || f.PlayersPerSide == request.MinTeamSize))
                        || (!racketSport && !teamSport));
                }
                if (format?.PlayersPerSide is int players)
                {
                    if (racketSport && players == 1 && teams)
                        return new ApiResponse<object?> { StatusCode = 400, Message = $"Thể thức \"{format.Name}\" là nội dung đơn, không thi đấu theo đội." };
                    if (racketSport && players == 2 && !teams)
                        return new ApiResponse<object?> { StatusCode = 400, Message = $"Thể thức \"{format.Name}\" là nội dung đôi, phải thi đấu theo đội 2 người (PREMADE_TEAMS)." };
                    if (teamSport && request.MinTeamSize.HasValue && request.MinTeamSize != players)
                        return new ApiResponse<object?> { StatusCode = 400, Message = $"Thể thức \"{format.Name}\" thi đấu {players} người mỗi đội, không khớp số người đá chính {request.MinTeamSize}." };
                    if (teamSport) request.MinTeamSize = players;
                }
                if (format != null && SportFormatRules.Validate(format, SportScoringRules.Resolve(sport.ScoringRule, sport.Name)) != null)
                {
                    if (request.SportFormatId.HasValue)
                        return new ApiResponse<object?> { StatusCode = 400, Message = $"Thể thức \"{format.Name}\" không còn hợp với luật môn {sport.Name}, vui lòng chọn thể thức khác." };
                    format = null;
                }
                if (format != null)
                {
                    formatId = format.Id;
                    formatJson = SportFormatRules.Serialize(SportFormatRules.Snapshot(format, sport.Name, sportRule!, SportScoringRules.Resolve(sport.ScoringRule, sport.Name)));
                }
            }
            if (teamSport)
            {
                // minTeamSize = số đá chính (có sẵn: bóng đá 5 / 7 / 11, bóng rổ 3 / 5; cộng số người của các thể thức Admin đang bật), bỏ trống = nhỏ nhất.
                // Tối đa tự tính: Admin đặt cho môn, không đặt thì gấp đôi (tính cả dự bị)
                var sizes = (await SportTeamFormats.FormatSizesAsync(_context, request.CategoryId)).GetValueOrDefault(request.CategoryId);
                var allowed = SportTeamFormats.AllowedTeamSizes(sport!.ScoringRule, sport.Name, sport.SportType, sizes);
                if ((request.MinTeamSize ?? allowed?.Min() ?? sport.MinTeamSize) is not int starters)
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"{sport.Name}: vui lòng nhập số người thi đấu chính mỗi đội (minTeamSize)." };
                if (allowed != null ? !allowed.Contains(starters) : starters is < 1 or > SportTeamFormats.MaxTeamSize)
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"{sport.Name}: số người đá chính mỗi đội (minTeamSize) chỉ nhận {(allowed != null ? string.Join(", ", allowed) : $"từ 1 đến {SportTeamFormats.MaxTeamSize}")}." };
                request.MinTeamSize = starters;
                request.MaxTeamSize = SportTeamFormats.MaxSquadSize(starters, sport.MaxTeamSize);
            }
            if (racketSport && request.CategoryType == TournamentCategoryType.PREMADE_TEAMS)
            {
                if ((request.MinTeamSize.HasValue && request.MinTeamSize != 2) || (request.MaxTeamSize.HasValue && request.MaxTeamSize != 2))
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Nội dung đôi của {sport!.Name} mỗi đội đúng 2 người." };
                request.MinTeamSize = 2;
                request.MaxTeamSize = 2;
            }

            if (request.MinParticipants.HasValue && (request.MinParticipants < 2 || request.MinParticipants > request.MaxParticipants))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Số đấu thủ tối thiểu phải từ 2 đến số tối đa." };
            if (request.MaxParticipants < 2)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu phải có số lượng người/đội tham gia tối đa từ 2 trở lên." };
            if (request.EntryFee < 0)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Phí tham gia không được âm." };
            if (request.Prizes != null && request.Prizes.Any(p => p.RewardAmount < 0))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Tiền thưởng không được âm." };
            if ((request.MinTeamSize.HasValue && (request.MinTeamSize < 1 || request.MinTeamSize > 50))
                || (request.MaxTeamSize.HasValue && (request.MaxTeamSize < 1 || request.MaxTeamSize > 50)))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Số thành viên mỗi đội phải từ 1 đến 50." };
            if (request.MinTeamSize.HasValue && request.MaxTeamSize.HasValue && request.MinTeamSize > request.MaxTeamSize)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Số thành viên tối thiểu mỗi đội không được lớn hơn tối đa." };

            var tier = string.IsNullOrWhiteSpace(request.Tier) ? TournamentTiers.Amateur : request.Tier.Trim().ToUpperInvariant();
            var purpose = string.IsNullOrWhiteSpace(request.Purpose) ? TournamentPurposes.Exchange : request.Purpose.Trim().ToUpperInvariant();
            var limitError = ResolveRatingLimits(tier, purpose, request, out var minRating, out var maxRating, out var minMatches);
            if (limitError != null) return new ApiResponse<object?> { StatusCode = 400, Message = limitError };

            var now = DateTimeOffset.UtcNow;
            var startDate = request.StartDate;
            var endDate = request.EndDate ?? startDate;
            var deadline = request.RegistrationDeadline ?? startDate?.Add(-DefaultRegistrationLead);
            if (deadline.HasValue && startDate.HasValue && deadline < now && request.RegistrationDeadline == null) deadline = startDate;
            var scheduleError = ValidateSchedule(startDate, endDate, deadline, now, request.EndDate.HasValue || request.RegistrationDeadline.HasValue)
                ?? ValidateImageAndRules(request.ImageUrl, request.Rules)
                ?? ValidateRulesFiles(CombineRulesFiles(request.RulesFileUrl, request.RulesFileUrls));
            if (scheduleError != null) return new ApiResponse<object?> { StatusCode = 400, Message = scheduleError };
            var imageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();
            var rules = string.IsNullOrWhiteSpace(request.Rules) ? null : request.Rules.Trim();
            var rulesFileUrls = CombineRulesFiles(request.RulesFileUrl, request.RulesFileUrls) ?? new List<string>();

            // 1 giải chỉ 1 thể thức, chốt ngay lúc tạo
            var defaultFormat = NormalizeFormat(request.DefaultBracketFormat);
            if (defaultFormat == "") return new ApiResponse<object?> { StatusCode = 400, Message = "Thể thức chỉ nhận: KNOCKOUT, ROUND_ROBIN, GROUP_KNOCKOUT." };

            var (requestedScheduleJson, requestedScheduleError) = await ValidateRequestedScheduleAsync(request.RequestedSchedule, request.FacilityId, request.CategoryId, startDate, endDate);
            if (requestedScheduleError != null) return new ApiResponse<object?> { StatusCode = 400, Message = requestedScheduleError };

            // Nhân sự nhập trong form: kiểm tra như thêm từng người, nhân sự điểm danh tối đa số sân × 2
            var staffInputs = new List<StaffInput>();
            foreach (var s in request.Staffs ?? new List<AddTournamentStaffRequest>())
            {
                var (input, inputError) = await ValidateStaffAsync(s);
                if (inputError != null) return inputError;
                staffInputs.Add(input!);
            }
            var staffAccounts = staffInputs.Where(s => s.AccountId.HasValue).Select(s => s.AccountId!.Value).ToList();
            if (staffAccounts.Count != staffAccounts.Distinct().Count())
                return new ApiResponse<object?> { StatusCode = 400, Message = "Có tài khoản bị nhập trùng trong danh sách nhân sự." };
            int checkInStaffs = staffInputs.Count(s => s.Role == TournamentStaffRoles.CheckIn);
            if (checkInStaffs > 0)
            {
                int maxCheckIn = await MaxCheckInStaffAsync(requestedScheduleJson, request.FacilityId, request.CategoryId);
                if (checkInStaffs > maxCheckIn) return new ApiResponse<object?> { StatusCode = 400, Message = CheckInStaffLimitMessage(maxCheckIn) };
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var tournamentId = Guid.NewGuid();
                _context.Tournaments.Add(new Tournament
                {
                    Id = tournamentId,
                    FacilityId = request.FacilityId,
                    OrganizerId = ownerId,
                    ApprovalStatus = approvalStatus,
                    Tier = tier, Purpose = purpose, MinRating = minRating, MaxRating = maxRating, MinRatedMatches = minMatches,
                    CategoryId = request.CategoryId,
                    SportFormatId = formatId, SportFormatJson = formatJson,
                    Name = request.Name,
                    CategoryType = request.CategoryType,
                    MaxParticipants = request.MaxParticipants,
                    MinParticipants = request.MinParticipants,
                    EntryFee = request.EntryFee,
                    Status = TournamentStatus.OPEN,
                    MinTeamSize = request.CategoryType == TournamentCategoryType.PREMADE_TEAMS ? request.MinTeamSize : null,
                    MaxTeamSize = request.CategoryType == TournamentCategoryType.PREMADE_TEAMS ? request.MaxTeamSize : null,
                    StartDate = startDate,
                    EndDate = endDate,
                    RegistrationDeadline = deadline,
                    ImageUrl = imageUrl,
                    Rules = rules,
                    RulesFileUrls = rulesFileUrls,
                    ContractFileUrl = contractFileUrl,
                    DocumentsJson = documents == null ? null : TournamentDocuments.Serialize(documents),
                    DefaultBracketFormat = defaultFormat,
                    Format = defaultFormat ?? FormatKnockout,
                    RequestedScheduleJson = requestedScheduleJson,
                    DrawSecret = NewDrawSecret(),
                    ApprovalDeadline = DateTimeOffset.UtcNow.Add(ApprovalWindow)
                });

                // Giải thưởng chỉ để hiển thị: BTC tự trao ngoài hệ thống, không giữ quỹ trong ví
                foreach (var p in request.Prizes ?? new List<PrizeDto>())
                {
                    _context.TournamentPrizes.Add(new TournamentPrize
                    {
                        Id = Guid.NewGuid(),
                        TournamentId = tournamentId,
                        Position = p.Position,
                        RewardAmount = p.RewardAmount
                    });
                }
                _context.TournamentStaffs.AddRange(staffInputs.Select(s => new TournamentStaff
                {
                    Id = Guid.NewGuid(), TournamentId = tournamentId, FullName = s.FullName, Phone = s.Phone, Role = s.Role, AccountId = s.AccountId, Note = s.Note
                }));

                await _context.SaveChangesAsync();

                // Giữ ngay các ca Ban tổ chức chọn (khóa dòng, ai giữ trước được trước) và tiền thuê sân trong ví Ban tổ chức
                decimal rentHeld = 0;
                var requestedSlotIds = RequestedSlotIds(requestedScheduleJson);
                if (requestedSlotIds.Count > 0)
                {
                    var hold = await RequestedSlotReservation.ReserveAsync(_context, tournamentId, requestedSlotIds, DateTimeOffset.UtcNow);
                    if (hold.Conflicts.Count > 0 || hold.BlockedSlots < requestedSlotIds.Count)
                    {
                        await tx.RollbackAsync();
                        return new ApiResponse<object?>
                        {
                            StatusCode = 409,
                            Message = $"{Math.Max(hold.Conflicts.Count, requestedSlotIds.Count - hold.BlockedSlots)} ca vừa có người đặt hoặc đang được giữ, chưa gửi giải. Vui lòng tải lại lịch và chọn ca khác.",
                            Data = hold
                        };
                    }
                    var heldSlots = await _context.CourtSlots.Where(sl => requestedSlotIds.Contains(sl.Id)).ToListAsync();
                    var created = await _context.Tournaments.FirstAsync(t => t.Id == tournamentId);
                    var (held, holdError) = await TournamentRentalHelper.HoldAsync(_context, _walletRepo, created, facility.OwnerId, heldSlots);
                    if (holdError != null)
                    {
                        await tx.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 400, Message = holdError };
                    }
                    rentHeld = held;
                    await _context.SaveChangesAsync();
                }
                await tx.CommitAsync();
                var approvalDeadline = DateTimeOffset.UtcNow.Add(ApprovalWindow);

                var hostName = await _context.Accounts.AsNoTracking().Where(a => a.Id == ownerId).Select(a => a.FullName).FirstOrDefaultAsync();
                var when = startDate.HasValue ? $", thi đấu từ {VietnamTime.Format(startDate.Value)}" : "";
                // Chủ sân biết có giải dùng cơ sở của mình (phản ánh với Admin nếu không có thỏa thuận thuê sân)
                if (!isFacilityOwner)
                    await NotifyTournamentAsync(new[] { facility.OwnerId }, "Có giải đấu đăng ký tổ chức tại cơ sở của bạn",
                        $"{hostName} đăng ký tổ chức giải \"{request.Name}\" tại {facility.Name}{when}, kèm hợp đồng thuê sân. Giải đang chờ Quản trị viên duyệt."
                        + (rentHeld > 0 ? $" Các ca đã chọn đang được giữ, tiền thuê {rentHeld:N0} Điểm được tạm giữ và chuyển cho bạn sau khi đá xong từng ca." : "")
                        + " Nếu bạn không ký thỏa thuận này, hãy báo Quản trị viên.", tournamentId);
                var adminIds = await _context.Accounts.AsNoTracking()
                    .Where(a => a.RoleId == RoleIds.Admin && a.IsActive && !a.IsDeleted).Select(a => a.Id).ToListAsync();
                await NotifyTournamentAsync(adminIds, "Có giải đấu chờ duyệt",
                    $"{hostName} tạo giải \"{request.Name}\" tại {facility.Name}{when}. Hãy kiểm tra"
                    + (isFacilityOwner ? "" : " hợp đồng thuê sân") + $" và duyệt trước {VietnamTime.Format(approvalDeadline)}; quá hạn giải tự bị từ chối, ca sân được trả lại.", tournamentId);
                foreach (var s in staffInputs.Where(s => s.AccountId.HasValue))
                    await NotifyTournamentAsync(new[] { s.AccountId!.Value }, "Bạn được thêm vào Ban tổ chức giải", StaffNotice(s.Role, request.Name), tournamentId);

                return new ApiResponse<object?>
                {
                    StatusCode = 201,
                    Message = "Đã tạo giải, chờ Quản trị viên duyệt trước khi công khai và nhận đăng ký."
                        + (requestedSlotIds.Count > 0 ? $" Đã giữ {requestedSlotIds.Count} ca sân" + (rentHeld > 0 ? $" và tạm giữ {rentHeld:N0} Điểm tiền thuê sân" : "") + "." : "")
                        + $" Hạn duyệt: {VietnamTime.Format(approvalDeadline)}.",
                    Data = new { tournamentId, approvalStatus, heldSlots = requestedSlotIds.Count, courtRentHeld = rentHeld, approvalDeadline = VietnamTime.ToVietnam(approvalDeadline) }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "CreateTournamentAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        /// <summary>Lỗi lịch giải: ngày bắt đầu trong tương lai, kết thúc không trước bắt đầu, hạn đăng ký không sau ngày bắt đầu</summary>
        private static string? ValidateSchedule(DateTimeOffset? start, DateTimeOffset? end, DateTimeOffset? deadline, DateTimeOffset now, bool otherDatesGiven)
        {
            if (!start.HasValue) return otherDatesGiven ? "Vui lòng nhập ngày bắt đầu (startDate) khi khai báo ngày kết thúc / hạn đăng ký." : null;
            if (start <= now) return "Ngày bắt đầu giải phải ở tương lai.";
            if (end.HasValue && end < start) return "Ngày kết thúc không được trước ngày bắt đầu.";
            if (end.HasValue && end > start.Value.AddDays(MaxTournamentDays)) return $"Giải đấu kéo dài tối đa {MaxTournamentDays} ngày kể từ ngày bắt đầu.";
            if (deadline.HasValue && deadline > start) return "Hạn đăng ký không được sau ngày bắt đầu giải.";
            if (deadline.HasValue && deadline <= now) return "Hạn đăng ký phải ở tương lai.";
            return null;
        }

        private static string? ValidateImageAndRules(string? imageUrl, string? rules)
        {
            if (!string.IsNullOrWhiteSpace(imageUrl) && (imageUrl.Trim().Length > 1000 || !Uri.TryCreate(imageUrl.Trim(), UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
                return "Ảnh giải đấu phải là link http/https (tối đa 1000 ký tự).";
            if (rules != null && rules.Trim().Length > 8000) return "Điều lệ giải tối đa 8000 ký tự.";
            return null;
        }

        /// <summary>Hạn đăng ký mặc định trước ngày bắt đầu giải (Tournament:RegistrationLeadMinutes, mặc định 48 giờ)</summary>
        public static TimeSpan DefaultRegistrationLead => TournamentRules.RegistrationLead;
        /// <summary>Giải kéo dài tối đa (Admin cấu hình, mặc định 30 ngày) kể từ ngày bắt đầu</summary>
        public static int MaxTournamentDays => RuntimeSettings.Int(SettingKeys.TournamentMaxDays);
        /// <summary>Điểm Fair Play tối thiểu của người ngoài muốn tổ chức giải (cùng ngưỡng với FairPlayRules.MinOrganizerScore)</summary>
        public static decimal MinOrganizerFairPlay => FairPlayRules.MinOrganizerScore;

        /// <summary>Buổi thi đấu và khung giờ hiển thị (giờ Việt Nam)</summary>
        public static IReadOnlyDictionary<string, (TimeSpan Start, TimeSpan End)> ScheduleSessions => new Dictionary<string, (TimeSpan, TimeSpan)>
        {
            ["MORNING"] = (RuntimeSettings.Hours(SettingKeys.TournamentMorningStartHour), RuntimeSettings.Hours(SettingKeys.TournamentAfternoonStartHour)),
            ["AFTERNOON"] = (RuntimeSettings.Hours(SettingKeys.TournamentAfternoonStartHour), RuntimeSettings.Hours(SettingKeys.TournamentEveningStartHour)),
            ["EVENING"] = (RuntimeSettings.Hours(SettingKeys.TournamentEveningStartHour), RuntimeSettings.Hours(SettingKeys.TournamentEveningEndHour)),
            ["FULL_DAY"] = (RuntimeSettings.Hours(SettingKeys.TournamentMorningStartHour), RuntimeSettings.Hours(SettingKeys.TournamentEveningEndHour))
        };

        private static string? ValidateRulesFile(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            url = url.Trim();
            return url.Length > 1000 || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                ? "File điều lệ phải là link http/https (tối đa 1000 ký tự)." : null;
        }

        private const int MaxRulesFiles = 10;

        /// <summary>Gộp rulesFileUrl (cách cũ, 1 file) vào đầu rulesFileUrls, bỏ link trống / trùng. null = không gửi trường nào</summary>
        private static List<string>? CombineRulesFiles(string? single, List<string>? many)
        {
            if (single == null && many == null) return null;
            var all = new List<string>();
            if (!string.IsNullOrWhiteSpace(single)) all.Add(single.Trim());
            if (many != null) all.AddRange(many.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()));
            return all.Distinct().ToList();
        }

        private static string? ValidateRulesFiles(List<string>? urls)
        {
            if (urls == null) return null;
            if (urls.Count > MaxRulesFiles) return $"Mỗi giải tối đa {MaxRulesFiles} file điều lệ.";
            return urls.Select(ValidateRulesFile).FirstOrDefault(e => e != null);
        }

        private static string? ValidateContractFile(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            url = url.Trim();
            return url.Length > 1000 || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                ? "File hợp đồng thuê sân phải là link http/https (tối đa 1000 ký tự)." : null;
        }

        /// <summary>Người ngoài tổ chức giải: hồ sơ eKYC đã được duyệt và Fair Play từ 80 trở lên</summary>
        private async Task<string?> OrganizerEligibilityErrorAsync(Guid userId)
        {
            var kyc = await _context.OwnerVerifications.AsNoTracking().Where(v => v.UserId == userId && !v.IsDeleted)
                .OrderByDescending(v => v.CreatedAt).Select(v => v.Status).FirstOrDefaultAsync();
            if (kyc != "APPROVED")
                return "Bạn cần xác minh danh tính (eKYC) và được Quản trị viên duyệt trước khi tổ chức giải tại cơ sở khác.";
            var fairPlay = await _context.Accounts.AsNoTracking().Where(a => a.Id == userId).Select(a => (decimal?)a.FairPlayScore).FirstOrDefaultAsync();
            if (fairPlay == null || fairPlay < MinOrganizerFairPlay)
                return $"Cần điểm Fair Play từ {MinOrganizerFairPlay:0} trở lên để tổ chức giải (hiện tại {fairPlay ?? 0:0.#}).";
            return null;
        }

        private sealed record ScheduleRow(string Date, string Session, int CourtCount, List<Guid>? CourtSlotIds = null);

        /// <summary>Các ca cụ thể Ban tổ chức đã chọn trong lịch sân yêu cầu (khóa khi Admin duyệt giải)</summary>
        internal static List<Guid> RequestedSlotIds(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new();
            try
            {
                return (System.Text.Json.JsonSerializer.Deserialize<List<ScheduleRow>>(json, ScheduleJsonOptions) ?? new())
                    .SelectMany(r => r.CourtSlotIds ?? new List<Guid>()).Distinct().ToList();
            }
            catch (System.Text.Json.JsonException) { return new(); }
        }

        private const int MaxRequestedSlots = 500;
        /// <summary>
        /// Ca đầu tiên Ban tổ chức chọn phải cách lúc gửi form ít nhất chừng này (mặc định 96 giờ = 4 ngày): 24h chờ duyệt
        /// + ít nhất 24h nhận đăng ký + hạn đăng ký trước giờ bắt đầu (Tournament:RegistrationLeadMinutes, mặc định 48h
        /// = 24h Ban tổ chức quyết định khi thiếu người + 24h chuẩn bị thi đấu)
        /// </summary>
        internal static TimeSpan MinSlotLead => ApprovalWindow + MinRegistrationOpen + DefaultRegistrationLead;
        /// <summary>Thời gian nhận đăng ký tối thiểu khi Admin duyệt sát hạn duyệt (Tournament:MinRegistrationOpenMinutes, mặc định 24 giờ)</summary>
        private static TimeSpan MinRegistrationOpen => TournamentRules.MinRegistrationOpen;
        /// <summary>Admin phải duyệt trong chừng này kể từ lúc gửi form; quá hạn tự từ chối, trả ca, hoàn tiền thuê sân (Tournament:ApprovalWindowMinutes, mặc định 24 giờ)</summary>
        internal static TimeSpan ApprovalWindow => TournamentRules.ApprovalWindow;
        /// <summary>Số giải đang chờ duyệt tối đa của 1 Ban tổ chức (chống gửi form ảo chiếm sân)</summary>
        internal static int MaxPendingPerOrganizer => RuntimeSettings.Int(SettingKeys.TournamentMaxPendingPerOrganizer);
        private static readonly System.Text.Json.JsonSerializerOptions ScheduleJsonOptions = new() { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };

        /// <summary>
        /// Kiểm tra lịch sân yêu cầu: ngày nằm trong [ngày bắt đầu, ngày kết thúc] (giờ Việt Nam), buổi hợp lệ,
        /// số sân không quá số sân con cùng môn đang hoạt động của cơ sở. Trả về JSON để lưu hoặc lỗi
        /// </summary>
        private async Task<(string? Json, string? Error)> ValidateRequestedScheduleAsync(List<RequestedScheduleItem>? items, Guid facilityId, Guid sportId, DateTimeOffset? start, DateTimeOffset? end)
        {
            if (items == null || items.Count == 0) return (null, null);
            if (!start.HasValue) return (null, "Vui lòng nhập ngày bắt đầu giải trước khi chọn lịch sân.");
            if (items.Count > MaxTournamentDays * 3) return (null, "Lịch sân quá nhiều dòng.");
            var firstDay = VietnamTime.ToVietnam(start.Value).Date;
            var lastDay = VietnamTime.ToVietnam(end ?? start.Value).Date;
            int maxCourts = await _context.Courts.AsNoTracking()
                .CountAsync(c => c.FacilityId == facilityId && c.CategoryId == sportId && !c.IsDeleted && c.Status == CourtStatuses.Active);

            // BTC chọn sân con theo buổi: gom mọi ca của các sân đó trong ngày / buổi vào CourtSlotIds rồi kiểm tra như ca cụ thể
            foreach (var item in items.Where(i => i?.CourtIds != null && i.CourtIds.Count > 0))
            {
                var session = item.Session?.Trim().ToUpperInvariant() ?? "";
                if (!ScheduleSessions.TryGetValue(session, out var window)) return (null, "Buổi thi đấu chỉ nhận: MORNING, AFTERNOON, EVENING, FULL_DAY.");
                var courtIds = item.CourtIds!.Distinct().ToList();
                if (courtIds.Count != item.CourtIds!.Count) return (null, "Có sân con bị chọn trùng.");
                var courtNames = await _context.Courts.AsNoTracking()
                    .Where(c => courtIds.Contains(c.Id) && c.FacilityId == facilityId && c.CategoryId == sportId && !c.IsDeleted && c.Status == CourtStatuses.Active)
                    .ToDictionaryAsync(c => c.Id, c => c.Name);
                if (courtNames.Count != courtIds.Count) return (null, "Có sân con không tồn tại, không thuộc cơ sở hoặc khác môn của giải.");
                var from = VietnamTime.ToUtc(item.Date.Date, window.Start);
                var to = VietnamTime.ToUtc(item.Date.Date, window.End);
                var courtSlots = await _context.CourtSlots.AsNoTracking()
                    .Where(sl => courtIds.Contains(sl.CourtId) && !sl.IsDeleted && sl.StartTime >= from && sl.EndTime <= to)
                    .Select(sl => new { sl.Id, sl.CourtId }).ToListAsync();
                var empty = courtIds.FirstOrDefault(id => courtSlots.All(sl => sl.CourtId != id));
                if (empty != Guid.Empty)
                    return (null, $"{courtNames[empty]} chưa có ca nào trong buổi {session} ngày {item.Date:dd/MM/yyyy}.");
                item.CourtSlotIds = (item.CourtSlotIds ?? new()).Concat(courtSlots.Select(sl => sl.Id)).ToList();
            }

            // Ca cụ thể BTC chọn: phải là ca chưa tới giờ, còn trống, của sân con cùng môn đang hoạt động tại cơ sở
            var allSlotIds = items.Where(i => i?.CourtSlotIds != null).SelectMany(i => i.CourtSlotIds!).ToList();
            if (allSlotIds.Count != allSlotIds.Distinct().Count()) return (null, "Có ca sân bị chọn trùng.");
            if (allSlotIds.Count > MaxRequestedSlots) return (null, $"Chỉ được chọn tối đa {MaxRequestedSlots} ca sân.");
            var now = DateTimeOffset.UtcNow;
            var slotInfo = await _context.CourtSlots.AsNoTracking()
                .Where(s => allSlotIds.Contains(s.Id) && !s.IsDeleted && s.Court.FacilityId == facilityId && s.Court.CategoryId == sportId
                    && !s.Court.IsDeleted && s.Court.Status == CourtStatuses.Active)
                .Select(s => new { s.Id, s.CourtId, s.StartTime, s.EndTime, s.Status,
                    HasBooking = _context.Bookings.Any(b => b.CourtSlotId == s.Id && !b.IsDeleted && b.Status != BookingStatus.CANCELLED) })
                .ToDictionaryAsync(s => s.Id);
            if (slotInfo.Count != allSlotIds.Count)
                return (null, "Có ca sân không tồn tại, không thuộc sân con cùng môn đang hoạt động của cơ sở.");
            foreach (var s in slotInfo.Values)
            {
                if (s.StartTime <= now) return (null, $"Ca {VietnamTime.Format(s.StartTime)} đã qua giờ, vui lòng chọn ca khác.");
                if (s.StartTime - now < MinSlotLead)
                    return (null, $"Ca {VietnamTime.Format(s.StartTime)} quá gần: ca thi đấu phải cách lúc gửi ít nhất {TournamentRules.Label((int)MinSlotLead.TotalMinutes)} (đủ thời gian duyệt giải, nhận đăng ký và xử lý khi thiếu người).");
                if (s.Status != CourtSlotStatus.Available || s.HasBooking)
                    return (null, $"Ca {VietnamTime.Format(s.StartTime)} không còn trống (đã có khách đặt / đang được giữ), vui lòng chọn ca khác.");
            }

            var rows = new List<ScheduleRow>();
            foreach (var item in items)
            {
                if (item == null) return (null, "Dòng lịch sân không hợp lệ.");
                var rowSlots = item.CourtSlotIds?.Select(id => slotInfo[id]).ToList() ?? new();
                var session = item.Session?.Trim().ToUpperInvariant() ?? "";
                if (!ScheduleSessions.ContainsKey(session)) return (null, "Buổi thi đấu chỉ nhận: MORNING, AFTERNOON, EVENING, FULL_DAY.");
                var day = item.Date.Date;
                if (day < firstDay || day > lastDay)
                    return (null, $"Ngày {day:dd/MM/yyyy} nằm ngoài thời gian giải ({firstDay:dd/MM/yyyy} - {lastDay:dd/MM/yyyy}).");
                // Đã chọn ca cụ thể: ca phải nằm trong ngày và buổi của dòng, số sân = số sân con có ca được chọn
                var (sessionStart, sessionEnd) = ScheduleSessions[session];
                foreach (var s in rowSlots)
                {
                    var st = VietnamTime.ToVietnam(s.StartTime);
                    var en = VietnamTime.ToVietnam(s.EndTime);
                    if (st.Date != day || st.TimeOfDay < sessionStart || (en.Date == day ? en.TimeOfDay : TimeSpan.FromHours(24)) > sessionEnd)
                        return (null, $"Ca {VietnamTime.Format(s.StartTime)} không nằm trong buổi {session} ngày {day:dd/MM/yyyy}.");
                }
                int courtCount = rowSlots.Count > 0 ? rowSlots.Select(s => s.CourtId).Distinct().Count() : item.CourtCount;
                if (courtCount < 1) return (null, $"Ngày {day:dd/MM/yyyy}: số sân cần ít nhất 1.");
                if (courtCount > maxCourts)
                    return (null, $"Ngày {day:dd/MM/yyyy}: cần {courtCount} sân nhưng cơ sở chỉ có {maxCourts} sân con cùng môn đang hoạt động.");
                var key = day.ToString("yyyy-MM-dd");
                if (rows.Any(r => r.Date == key && (r.Session == session || r.Session == "FULL_DAY" || session == "FULL_DAY")))
                    return (null, $"Ngày {day:dd/MM/yyyy} bị trùng buổi thi đấu.");
                rows.Add(new ScheduleRow(key, session, courtCount, rowSlots.Count > 0 ? item.CourtSlotIds!.ToList() : null));
            }
            return (System.Text.Json.JsonSerializer.Serialize(rows.OrderBy(r => r.Date).ThenBy(r => r.Session), ScheduleJsonOptions), null);
        }

        /// <summary>
        /// Cửa sổ chọn sân khi tạo giải: các sân con cùng môn đang hoạt động của cơ sở, mỗi sân kèm các ca trong ngày / buổi.
        /// Sân chọn được (available) khi có ca trong buổi và mọi ca đều trống, chưa có khách đặt, cách lúc gửi ít nhất MinSlotLead (mặc định 96 giờ)
        /// </summary>
        public async Task<ApiResponse<object?>> GetCourtAvailabilityAsync(Guid facilityId, Guid categoryId, DateTime date, string? session)
        {
            var key = session?.Trim().ToUpperInvariant() ?? "";
            if (!ScheduleSessions.TryGetValue(key, out var window))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Buổi thi đấu chỉ nhận: MORNING, AFTERNOON, EVENING, FULL_DAY." };
            var from = VietnamTime.ToUtc(date.Date, window.Start);
            var to = VietnamTime.ToUtc(date.Date, window.End);
            var now = DateTimeOffset.UtcNow;
            var courts = await _context.Courts.AsNoTracking()
                .Where(c => c.FacilityId == facilityId && c.CategoryId == categoryId && !c.IsDeleted && c.Status == CourtStatuses.Active)
                .OrderBy(c => c.Name).Select(c => new { c.Id, c.Name }).ToListAsync();
            var ids = courts.Select(c => c.Id).ToList();
            var slots = await _context.CourtSlots.AsNoTracking()
                .Where(sl => ids.Contains(sl.CourtId) && !sl.IsDeleted && sl.StartTime >= from && sl.EndTime <= to)
                .OrderBy(sl => sl.StartTime)
                .Select(sl => new { sl.Id, sl.CourtId, sl.StartTime, sl.EndTime, sl.Status,
                    HasBooking = _context.Bookings.Any(b => b.CourtSlotId == sl.Id && !b.IsDeleted && b.Status != BookingStatus.CANCELLED) })
                .ToListAsync();

            static string? BusyReason(CourtSlotStatus status, bool hasBooking) =>
                hasBooking || status == CourtSlotStatus.Booked ? "Đã có khách đặt"
                : status == CourtSlotStatus.Locking ? "Đang được giữ chỗ"
                : status == CourtSlotStatus.Reserved ? "Đã được giữ cho giải / trận đấu khác"
                : status == CourtSlotStatus.Maintenance ? "Sân đang bảo trì"
                : status != CourtSlotStatus.Available ? "Ca không còn trống" : null;

            var data = courts.Select(c =>
            {
                var cs = slots.Where(sl => sl.CourtId == c.Id).Select(sl =>
                {
                    var reason = sl.StartTime - now < MinSlotLead ? $"Quá gần: phải cách lúc gửi ít nhất {TournamentRules.Label((int)MinSlotLead.TotalMinutes)}" : BusyReason(sl.Status, sl.HasBooking);
                    return new CourtAvailabilitySlotResponse
                    {
                        SlotId = sl.Id, StartTime = VietnamTime.ToVietnam(sl.StartTime), EndTime = VietnamTime.ToVietnam(sl.EndTime),
                        Available = reason == null, Reason = reason
                    };
                }).ToList();
                return new CourtAvailabilityResponse
                {
                    CourtId = c.Id, CourtName = c.Name, TotalSlots = cs.Count, FreeSlots = cs.Count(x => x.Available),
                    Available = cs.Count > 0 && cs.All(x => x.Available),
                    Reason = cs.Count == 0 ? "Chưa có ca trong buổi này" : cs.FirstOrDefault(x => !x.Available)?.Reason,
                    Slots = cs
                };
            }).ToList();
            return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = data };
        }

        /// <summary>Lịch sân yêu cầu đọc từ JSON, kèm khung giờ của buổi để hiển thị</summary>
        private static List<RequestedScheduleResponse> ParseRequestedSchedule(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new();
            try
            {
                return (System.Text.Json.JsonSerializer.Deserialize<List<ScheduleRow>>(json, ScheduleJsonOptions) ?? new())
                    .Select(r => new RequestedScheduleResponse
                    {
                        Date = r.Date, Session = r.Session, CourtCount = r.CourtCount, CourtSlotIds = r.CourtSlotIds ?? new(),
                        StartTime = ScheduleSessions.TryGetValue(r.Session, out var h) ? h.Start.ToString(@"hh\:mm") : null,
                        EndTime = ScheduleSessions.TryGetValue(r.Session, out var h2) ? h2.End.ToString(@"hh\:mm") : null
                    }).ToList();
            }
            catch (System.Text.Json.JsonException) { return new(); }
        }

        /// <summary>
        /// Còn nhận đăng ký: đang mở (OPEN), đã duyệt, không bị khóa và chưa quá hạn.
        /// Không có hạn đăng ký thì hết nhận khi giải đã bắt đầu thi đấu
        /// </summary>
        internal static bool IsRegistrationOpen(Tournament t, DateTimeOffset now) =>
            t.Status == TournamentStatus.OPEN && !t.IsDeleted && !t.IsLocked && t.ApprovalStatus == TournamentApprovalStatuses.Approved
            && (t.RegistrationDeadline != null ? now <= t.RegistrationDeadline : (t.StartDate == null || now < t.StartDate));

        /// <summary>Đủ suất: số đã đăng ký (giải đội tính theo số đội, như lúc chặn đăng ký) đạt MaxParticipants</summary>
        internal static bool IsFull(Tournament t, int registered) => t.MaxParticipants > 0 && registered >= t.MaxParticipants;

        /// <summary>Số suất đã đăng ký của từng giải: giải đội tính theo số đội, giải khác tính theo số người</summary>
        private async Task<Dictionary<Guid, int>> RegisteredCountsAsync(IEnumerable<Tournament> tours)
        {
            var list = tours.ToList();
            var ids = list.Select(t => t.Id).Distinct().ToList();
            var teamTours = list.Where(t => t.CategoryType == TournamentCategoryType.PREMADE_TEAMS).Select(t => t.Id).ToHashSet();
            var rows = await _context.TournamentParticipants.AsNoTracking()
                .Where(p => ids.Contains(p.TournamentId) && !p.IsDeleted)
                .Select(p => new { p.TournamentId, p.TeamId, p.Id }).ToListAsync();
            return rows.GroupBy(r => r.TournamentId).ToDictionary(g => g.Key,
                g => teamTours.Contains(g.Key) ? g.Select(r => r.TeamId ?? r.Id).Distinct().Count() : g.Count());
        }

        public async Task<ApiResponse<object?>> UpdateTournamentInfoAsync(Guid actorId, Guid tournamentId, UpdateTournamentInfoRequest request, bool isAdmin = false)
        {
            if (request == null) return new ApiResponse<object?> { StatusCode = 400, Message = "Dữ liệu không hợp lệ." };
            var tour = await _context.Tournaments.Include(t => t.Facility).FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };
            if (!isAdmin && tour.OrganizerId != actorId)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền sửa giải đấu này." };
            // Lệ phí chốt từ lúc tạo giải: không được đổi (gửi lại đúng lệ phí hiện tại thì bỏ qua)
            if (request.EntryFee.HasValue && request.EntryFee.Value != tour.EntryFee)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Không được đổi lệ phí sau khi đã tạo giải." };
            if (tour.Status == TournamentStatus.CANCELLED)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu đã bị hủy." };

            // Hồ sơ theo ô: ô nào đổi thì điền trường cũ tương ứng để dùng chung luật khóa điều lệ (sau khi sinh sơ đồ) / hợp đồng (chỉ khi chờ duyệt)
            var (documents, documentsError) = TournamentDocuments.Validate(request.Documents);
            if (documentsError != null) return new ApiResponse<object?> { StatusCode = 400, Message = documentsError };
            var currentDocs = TournamentDocuments.Read(tour.DocumentsJson, tour.RulesFileUrls, tour.ContractFileUrl);
            if (documents != null)
            {
                static string Key(IEnumerable<TournamentDocuments.Item> items, bool contract) => string.Join("|", items
                    .Where(i => (i.Type == TournamentDocuments.Contract) == contract).OrderBy(i => i.Type).Select(i => i.Type + ":" + i.Url + ":" + i.FileName));
                request.RulesFileUrl = null;
                request.RulesFileUrls = Key(documents, false) != Key(currentDocs, false)
                    ? documents.Where(d => d.Type == TournamentDocuments.Rules).Select(d => d.Url).ToList() : null;
                request.ContractFileUrl = Key(documents, true) != Key(currentDocs, true)
                    ? documents.FirstOrDefault(d => d.Type == TournamentDocuments.Contract)?.Url ?? "" : null;
            }

            bool datesChanged = request.StartDate.HasValue || request.EndDate.HasValue || request.RegistrationDeadline.HasValue;
            if (datesChanged && tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu đã chốt danh sách / đang thi đấu, không thể đổi lịch giải." };

            // Giải đã sinh sơ đồ (đang thi đấu / đã xong): khóa điều lệ, file điều lệ.
            // Lệ phí đã bị khóa ở trên (không bao giờ đổi được)
            var rulesFileUrls = CombineRulesFiles(request.RulesFileUrl, request.RulesFileUrls);
            bool rulesChanged = request.Rules != null || rulesFileUrls != null;
            if (rulesChanged && (tour.Status is TournamentStatus.IN_PROGRESS or TournamentStatus.FINISHED))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đã sinh sơ đồ thi đấu, không thể sửa điều lệ hoặc file điều lệ." };

            var now = DateTimeOffset.UtcNow;
            var start = request.StartDate ?? tour.StartDate;
            var end = request.EndDate ?? (request.StartDate.HasValue && tour.EndDate < request.StartDate ? request.StartDate : tour.EndDate ?? start);
            var deadline = request.RegistrationDeadline ?? (request.StartDate.HasValue && tour.RegistrationDeadline == null ? start?.Add(-DefaultRegistrationLead) : tour.RegistrationDeadline);
            // Không gia hạn đăng ký: hạn mới không được muộn hơn hạn hiện tại (chưa có hạn thì tính tới ngày bắt đầu cũ), chỉ được rút ngắn
            var currentDeadline = tour.RegistrationDeadline ?? tour.StartDate;
            if (datesChanged && currentDeadline.HasValue && deadline > currentDeadline)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Không được gia hạn hạn đăng ký (hiện tại {VietnamTime.Format(currentDeadline.Value)}), chỉ được rút ngắn." };
            var error = (datesChanged ? ValidateSchedule(start, end, deadline, now, true) : null)
                ?? ValidateImageAndRules(request.ImageUrl, request.Rules)
                ?? ValidateRulesFiles(rulesFileUrls);
            var name = request.Name?.Trim();
            if (error == null && name != null && (name.Length < 2 || name.Length > 255)) error = "Tên giải phải từ 2 đến 255 ký tự.";
            // Hợp đồng thuê sân: chỉ thay khi giải còn chờ Admin duyệt; Ban tổ chức không phải chủ sân không được xóa
            if (error == null && request.ContractFileUrl != null)
            {
                if (!TournamentApprovalStatuses.IsPending(tour.ApprovalStatus)) error = "Chỉ thay hợp đồng thuê sân khi giải đang chờ Quản trị viên duyệt.";
                else if (string.IsNullOrWhiteSpace(request.ContractFileUrl) && tour.OrganizerId != tour.Facility.OwnerId) error = "Giải của Ban tổ chức không phải chủ sân bắt buộc có hợp đồng thuê sân.";
                else error = ValidateContractFile(request.ContractFileUrl);
            }
            if (error != null) return new ApiResponse<object?> { StatusCode = 400, Message = error };

            if (datesChanged) { tour.StartDate = start; tour.EndDate = end; tour.RegistrationDeadline = deadline; }
            if (request.ImageUrl != null) tour.ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();
            if (request.Rules != null) tour.Rules = string.IsNullOrWhiteSpace(request.Rules) ? null : request.Rules.Trim();
            if (rulesFileUrls != null) tour.RulesFileUrls = rulesFileUrls;
            if (request.ContractFileUrl != null) tour.ContractFileUrl = string.IsNullOrWhiteSpace(request.ContractFileUrl) ? null : request.ContractFileUrl.Trim();
            if (documents != null) tour.DocumentsJson = TournamentDocuments.Serialize(documents);
            else if (tour.DocumentsJson != null && (rulesFileUrls != null || request.ContractFileUrl != null))
            {
                // FE cũ sửa file qua trường cũ: cập nhật ô điều lệ / hợp đồng tương ứng, giữ nguyên các ô khác
                var kept = currentDocs.Where(d => !(rulesFileUrls != null && d.Type == TournamentDocuments.Rules)
                    && !(request.ContractFileUrl != null && d.Type == TournamentDocuments.Contract)).ToList();
                if (rulesFileUrls != null) kept.AddRange(rulesFileUrls.Select(u => new TournamentDocuments.Item { Type = TournamentDocuments.Rules, Url = u, FileName = TournamentDocuments.FileNameFromUrl(u) }));
                if (!string.IsNullOrWhiteSpace(tour.ContractFileUrl) && request.ContractFileUrl != null)
                    kept.Add(new TournamentDocuments.Item { Type = TournamentDocuments.Contract, Url = tour.ContractFileUrl, FileName = TournamentDocuments.FileNameFromUrl(tour.ContractFileUrl) });
                tour.DocumentsJson = TournamentDocuments.Serialize(kept);
            }
            if (!string.IsNullOrEmpty(name)) tour.Name = name;
            await _context.SaveChangesAsync();

            if (datesChanged || rulesChanged)
            {
                var participantUserIds = await _context.TournamentParticipants
                    .Where(p => p.TournamentId == tour.Id && !p.IsDeleted && p.UserId != null)
                    .Select(p => p.UserId!.Value).Distinct().ToListAsync();
                if (datesChanged)
                    await NotifyTournamentAsync(participantUserIds, "Giải đấu đổi lịch",
                        $"{tour.Name} đổi lịch: thi đấu từ {(start.HasValue ? VietnamTime.Format(start.Value) : "chưa xác định")}"
                        + (deadline.HasValue ? $", hạn đăng ký {VietnamTime.Format(deadline.Value)}." : "."), tour.Id);
                if (rulesChanged)
                    await NotifyTournamentAsync(participantUserIds, "Giải đấu cập nhật điều lệ",
                        $"Ban tổ chức đã cập nhật điều lệ giải {tour.Name}. Vui lòng xem lại điều lệ trước khi thi đấu.", tour.Id);
            }
            return await GetTournamentDetailAsync(tour.Id, actorId, isAdmin);
        }

        public async Task<ApiResponse<object?>> GetMyTournamentsAsync(Guid ownerId, bool atMyFacilities = false)
        {
            try
            {
                // atMyFacilities: giải người khác tổ chức tại cơ sở của chủ sân (để chủ sân thấy lịch và giữ sân cho giải)
                var tours = await _context.Tournaments
                    .Include(t => t.Facility)
                    .Include(t => t.Prizes.Where(pr => !pr.IsDeleted))
                    .Where(t => (atMyFacilities ? (t.Facility.OwnerId == ownerId || _context.TournamentFacilities.Any(f => f.TournamentId == t.Id && !f.IsDeleted
                            && f.Status == TournamentFacilityStatuses.Approved && f.Facility.OwnerId == ownerId)) && t.OrganizerId != ownerId : t.OrganizerId == ownerId)
                        && !t.IsDeleted)
                    .OrderByDescending(t => t.Id)
                    .ToListAsync();

                var tourIds = tours.Select(t => t.Id).ToList();
                var participantCounts = await _context.TournamentParticipants
                    .Where(p => tourIds.Contains(p.TournamentId) && !p.IsDeleted)
                    .GroupBy(p => p.TournamentId)
                    .Select(g => new { TournamentId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.TournamentId, x => x.Count);

                var categoryIds = tours.Select(p => p.CategoryId).Distinct().ToList();
                var categories = await _context.SportCategories
                    .Where(c => categoryIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, c => c.Name);
                var organizerIds = tours.Select(p => p.OrganizerId).Distinct().ToList();
                var organizerNames = await _context.Accounts.AsNoTracking()
                    .Where(a => organizerIds.Contains(a.Id))
                    .ToDictionaryAsync(a => a.Id, a => a.FullName);

                var regCounts = await RegisteredCountsAsync(tours);
                // Tiền thuê sân của giải người ngoài tổ chức tại cơ sở của chủ sân: đang giữ / chủ sân đã nhận (đã trừ phí)
                var rents = await _context.TournamentCourtRentals.AsNoTracking()
                    .Where(r => tourIds.Contains(r.TournamentId) && !r.IsDeleted && r.OwnerId == ownerId)
                    .GroupBy(r => r.TournamentId)
                    .Select(g => new
                    {
                        g.Key,
                        Held = g.Where(r => r.Status == TournamentRentalStatuses.Held).Sum(r => r.Amount),
                        Earned = g.Where(r => r.Status == TournamentRentalStatuses.Settled).Sum(r => r.OwnerEarning)
                    })
                    .ToDictionaryAsync(x => x.Key);
                var result = tours.Select(t => new MyTournamentOwnerResponse
                {
                    CourtRentHeld = rents.TryGetValue(t.Id, out var rh) ? rh.Held : 0,
                    CourtRentEarned = rents.TryGetValue(t.Id, out var re) ? re.Earned : 0,
                    Id = t.Id,
                    Name = t.Name,
                    OrganizerId = t.OrganizerId,
                    OrganizerName = organizerNames.GetValueOrDefault(t.OrganizerId),
                    IsOrganizer = t.OrganizerId == ownerId,
                    Purpose = t.Purpose,
                    Tier = t.Tier,
                    Status = t.Status.ToString(),
                    ApprovalStatus = t.ApprovalStatus,
                    ApprovalNote = t.ApprovalNote,
                    FacilityId = t.FacilityId,
                    FacilityName = t.Facility?.Name ?? "",
                    CategoryId = t.CategoryId,
                    CategoryName = categories.GetValueOrDefault(t.CategoryId),
                    CategoryType = t.CategoryType.ToString(),
                    CategoryTypeName = GetCategoryTypeName(t.CategoryType),
                    RegistrationGuide = GetRegistrationGuide(t.CategoryType),
                    Format = t.Format,
                    MaxParticipants = t.MaxParticipants,
                    MinTeamSize = t.MinTeamSize,
                    MaxTeamSize = t.MaxTeamSize,
                    TotalParticipants = participantCounts.GetValueOrDefault(t.Id, 0),
                    EntryFee = t.EntryFee,
                    StartDate = t.StartDate,
                    EndDate = t.EndDate,
                    RegistrationDeadline = t.RegistrationDeadline,
                    IsFull = IsFull(t, regCounts.GetValueOrDefault(t.Id)),
                    IsRegistrationOpen = IsRegistrationOpen(t, DateTimeOffset.UtcNow) && !IsFull(t, regCounts.GetValueOrDefault(t.Id)),
                    ImageUrl = t.ImageUrl,
                    Prizes = t.Prizes.Select(pr => new TournamentPrizeResponse
                    {
                        Id = pr.Id,
                        Position = pr.Position,
                        RewardAmount = pr.RewardAmount
                    }).ToList()
                }).ToList();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = result };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetMyTournamentsAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        public async Task<ApiResponse<object?>> ExecuteRandomPairingAsync(Guid tournamentId, Guid ownerId, bool isAdmin = false)
        {
            var tour = await _context.Tournaments
                .Include(t => t.Facility)
                .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

            if (tour == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };

            if (tour.OrganizerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền thao tác trên giải đấu của cơ sở này." };

            if (tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu không ở trạng thái mở đăng ký." };

            if (tour.CategoryType != TournamentCategoryType.RANDOM_DOUBLES)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Bảng đấu này không phải thể thức ghép đôi ngẫu nhiên (RANDOM_DOUBLES)." };

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var players = await _context.TournamentParticipants
                    .Include(p => p.User)
                    .Where(p => p.TournamentId == tournamentId && !p.TeamId.HasValue && !p.IsDeleted)
                    .ToListAsync();

                if (players.Count < 2)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Cần tối thiểu 2 người chơi để ghép đôi." };

                if (players.Count % 2 != 0)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Số lượng người chơi lẻ, không thể ghép đôi hoàn hảo." };

                // Shuffle ngẫu nhiên
                var random = new Random();
                players = players.OrderBy(_ => random.Next()).ToList();

                for (int i = 0; i < players.Count; i += 2)
                {
                    var p1 = players[i];
                    var p2 = players[i + 1];

                    var p1Name = p1.User?.FullName ?? "VĐV 1";
                    var p2Name = p2.User?.FullName ?? "VĐV 2";

                    // Tạo Team mới đại diện cho cặp đôi
                    var team = new Team
                    {
                        Id = Guid.NewGuid(),
                        Name = $"Cặp đôi: {p1Name} & {p2Name}",
                        SportCategoryId = tour.CategoryId,
                        IsAutoGenerated = true,
                        CreatedById = p1.UserId!.Value,
                        CreateAt = DateTimeOffset.UtcNow
                    };
                    _context.Teams.Add(team);

                    // Thêm cả hai VĐV vào danh sách thành viên của Team
                    _context.TeamMembers.Add(new TeamMember
                    {
                        Id = Guid.NewGuid(),
                        TeamId = team.Id,
                        AccountId = p1.UserId!.Value,
                        JoinedAt = DateTimeOffset.UtcNow
                    });

                    _context.TeamMembers.Add(new TeamMember
                    {
                        Id = Guid.NewGuid(),
                        TeamId = team.Id,
                        AccountId = p2.UserId!.Value,
                        JoinedAt = DateTimeOffset.UtcNow
                    });

                    // Cập nhật TeamId cho cả hai TournamentParticipant p1 và p2 (giữ nguyên mã vé và trạng thái)
                    p1.TeamId = team.Id;
                    p2.TeamId = team.Id;
                    _context.TournamentParticipants.Update(p1);
                    _context.TournamentParticipants.Update(p2);
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Bốc thăm ghép đôi ngẫu nhiên hoàn tất. Các đội thi đấu đã được tạo thành công." };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "ExecuteRandomPairingAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        public async Task<ApiResponse<object?>> GenerateBracketAsync(Guid tournamentId, Guid ownerId, bool isAdmin = false, string? format = null, string? seeding = null)
        {
            var tour = await _context.Tournaments
                .Include(t => t.Facility)
                .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

            if (tour == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };

            if (tour.OrganizerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền thao tác trên giải đấu của cơ sở này." };

            if (tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu không ở trạng thái mở đăng ký (đã chốt nhánh hoặc kết thúc)." };

            var existingMatches = await _context.BracketMatches.AnyAsync(m => m.TournamentId == tournamentId);
            if (existingMatches)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu này đã sinh sơ đồ nhánh đấu trước đó." };

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Khóa dòng bảng đấu: lượt rút đăng ký / hủy giải cùng lúc phải xong trước khi đọc danh sách người tham gia
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = {tournamentId} FOR UPDATE");
                await _context.Entry(tour).ReloadAsync();
                if (tour.Status != TournamentStatus.OPEN)
                {
                    await tx.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu không ở trạng thái mở đăng ký (đã chốt nhánh hoặc kết thúc)." };
                }

                var participants = await _context.TournamentParticipants
                    .Where(p => p.TournamentId == tournamentId && !p.IsDeleted)
                    .ToListAsync();

                // Bảng ghép đôi ngẫu nhiên: mọi người phải đã có cặp (đúng 2 người / cặp) mới sinh sơ đồ
                if (tour.CategoryType == TournamentCategoryType.RANDOM_DOUBLES
                    && (participants.Any(p => !p.TeamId.HasValue) || participants.GroupBy(p => p.TeamId).Any(g => g.Count() != 2)))
                {
                    await tx.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Bảng ghép đôi ngẫu nhiên còn người chưa có cặp. Hãy bốc thăm ghép cặp trước khi sinh sơ đồ." };
                }

                // Gom nhóm theo TeamId (nếu là giải đấu đội/đôi) hoặc theo ParticipantId (nếu đấu đơn)
                var distinctCompetitors = participants
                    .GroupBy(p => p.TeamId.HasValue ? p.TeamId.Value : p.Id)
                    .Select(g => g.First())
                    .ToList();

                if (distinctCompetitors.Count < 2)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Không đủ số lượng VĐV / đội để xếp lịch thi đấu (tối thiểu 2)." };

                int numTeams = distinctCompetitors.Count;
                // BTC chọn thể thức; không chọn thì hệ thống gợi ý theo số đấu thủ
                var requested = NormalizeFormat(format);
                if (requested == "")
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Thể thức chỉ nhận: KNOCKOUT, ROUND_ROBIN, GROUP_KNOCKOUT." };
                // Giải đã chốt thể thức lúc tạo: không đổi được khi sinh sơ đồ
                if (tour.DefaultBracketFormat != null && requested != null && requested != tour.DefaultBracketFormat)
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Giải đã chốt thể thức {tour.DefaultBracketFormat} lúc tạo, không thể đổi sang thể thức khác." };
                var chosen = requested ?? tour.DefaultBracketFormat ?? SuggestFormat(numTeams);
                var formatError = ValidateFormat(chosen, numTeams);
                if (formatError != null) return new ApiResponse<object?> { StatusCode = 400, Message = formatError };

                var seedingMode = ResolveSeeding(tour, distinctCompetitors, seeding);
                if (seedingMode == "") return Res(400, "Cách xếp hạt giống chỉ nhận: RANDOM, ELO, MANUAL.");
                if (seedingMode == SeedingManual && !distinctCompetitors.Any(c => c.Seed.HasValue)) return Res(400, "Chưa có hạt giống nào. Hãy xếp hạt giống trước hoặc chọn cách bốc thăm khác.");
                var (seeded, draw) = await DrawAsync(tour, distinctCompetitors, seedingMode, chosen);
                tour.DrawResultJson = System.Text.Json.JsonSerializer.Serialize(draw);
                var matches = chosen switch
                {
                    FormatRoundRobin => BuildGroups(tournamentId, seeded, 1),
                    FormatGroupKnockout => BuildGroups(tournamentId, seeded, (numTeams + 3) / 4),
                    _ => BuildKnockout(tournamentId, seeded)
                };
                tour.Format = chosen;

                _context.BracketMatches.AddRange(matches);

                // Chốt sổ: Cập nhật trạng thái giải đấu sang IN_PROGRESS để chặn người chơi nộp tiền đăng ký tiếp
                tour.Status = TournamentStatus.IN_PROGRESS;
                _context.Tournaments.Update(tour);

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                await NotifyTournamentAsync(await GetParticipantUserIdsAsync(participants.Select(p => p.Id)), "Giải đấu đã bắt đầu",
                    $"{tour.Name} đã chốt danh sách và có sơ đồ thi đấu. Hãy xem lịch thi đấu của bạn.", tour.Id);

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Chốt sổ và sinh nhánh đấu thành công ({chosen}) với {matches.Count} trận đấu ({numTeams} đấu thủ/đội). Trạng thái giải đấu chuyển sang IN_PROGRESS."
                        + (draw.Unavoidable.Count > 0 ? $" Không tránh được {draw.Unavoidable.Count} cặp cùng câu lạc bộ / đơn vị gặp nhau sớm." : ""),
                    Data = new { format = chosen, seeding = seedingMode, matches = matches.Count, competitors = numTeams, swaps = draw.Swaps.Count, unavoidable = draw.Unavoidable }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "GenerateBracketAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        /// <summary>
        /// Ban tổ chức thêm người vào bảng đấu: không còn thêm thẳng (bỏ qua kiểm tra và lệ phí). Giải nội bộ: gửi lời mời,
        /// người được mời chấp nhận mới được đăng ký. Giải khác: người chơi tự đăng ký. Admin chỉ theo dõi giải.
        /// </summary>
        public async Task<ApiResponse<object?>> AddParticipantAsync(Guid ownerId, Guid tournamentId, AddTournamentParticipantRequest request, bool isAdmin = false)
        {
            if (isAdmin) return new ApiResponse<object?> { StatusCode = 403, Message = "Quản trị viên chỉ theo dõi giải, không thêm người thi đấu." };
            var res = await InviteAsync(ownerId, tournamentId, request);
            return new ApiResponse<object?> { StatusCode = res.StatusCode, Message = res.Message, Data = res.Data };
        }

        public async Task<ApiResponse<object?>> RemoveParticipantAsync(Guid ownerId, Guid tournamentId, Guid participantId, string? reason, bool isAdmin = false)
        {
            reason = reason?.Trim();
            if (string.IsNullOrEmpty(reason))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng nhập lý do xóa người tham gia." };
            if (reason.Length > 500)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Lý do tối đa 500 ký tự." };

            var tour = await _context.Tournaments
                .Include(t => t.Facility)
                .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

            if (tour == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Bảng đấu không tồn tại." };

            if (tour.OrganizerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền quản lý giải đấu này." };

            if (tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Không thể xóa người tham gia khi giải đấu đã chốt sơ đồ nhánh hoặc đang diễn ra." };

            var participant = await _context.TournamentParticipants
                .Include(p => p.User)
                .Include(p => p.Team)
                .FirstOrDefaultAsync(p => p.Id == participantId && p.TournamentId == tournamentId && !p.IsDeleted);

            if (participant == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy người tham gia trong bảng đấu này." };

            var removed = participant.TeamId.HasValue
                ? await _context.TournamentParticipants
                    .Where(p => p.TournamentId == tournamentId && p.TeamId == participant.TeamId.Value && !p.IsDeleted)
                    .ToListAsync()
                : new List<TournamentParticipant> { participant };
            var removedUserIds = removed.Where(p => p.UserId.HasValue).Select(p => p.UserId!.Value).Distinct().ToList();

            decimal refunded;
            using (var tx = await _context.Database.BeginTransactionAsync())
            {
                // BTC xóa người: luôn hoàn 100% lệ phí về đúng ví đã trả (kể cả sau hạn đăng ký)
                refunded = await RefundHeldFeesAsync(tournamentId, removedUserIds);
                foreach (var tp in removed)
                {
                    tp.IsDeleted = true;
                    tp.PaymentStatus = PaymentStatus.REFUNDED;
                    tp.QrCode = null;
                }
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            }

            var displayName = participant.Team?.Name ?? participant.User?.FullName ?? "Người tham gia";
            await NotifyTournamentAsync(removedUserIds, "Bạn đã bị xóa khỏi giải đấu",
                $"Ban tổ chức đã xóa {(participant.TeamId.HasValue ? $"đội \"{displayName}\"" : "bạn")} khỏi bảng \"{tour.Name}\". Lý do: {reason}."
                + (refunded > 0 ? " Lệ phí đã được hoàn về ví." : ""), tour.Id);
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Đã xóa '{displayName}' khỏi danh sách bảng đấu thành công." + (refunded > 0 ? $" Đã hoàn {refunded:N0} Điểm lệ phí." : ""),
                Data = new { refundedAmount = refunded }
            };
        }

        public Task<ApiResponse<object?>> CheckInParticipantAsync(Guid ownerId, Guid tournamentId, CheckInTournamentRequest request, bool isAdmin = false) =>
            CheckInParticipantCoreAsync(ownerId, tournamentId, request, isAdmin, previewOnly: false);

        /// <summary>
        /// Kiểm tra mã trước khi điểm danh (Ban tổ chức / Admin / nhân sự điểm danh): chạy đúng các bước như điểm danh thật nhưng không ghi gì.
        /// Nhận ra vé thì trả 200 kèm chủ vé (họ tên, ảnh đại diện để đối chiếu), trận sẽ điểm danh và canCheckIn / reason
        /// </summary>
        public Task<ApiResponse<object?>> PreviewCheckInParticipantAsync(Guid ownerId, Guid tournamentId, CheckInTournamentRequest request, bool isAdmin = false) =>
            CheckInParticipantCoreAsync(ownerId, tournamentId, request, isAdmin, previewOnly: true);

        private async Task<ApiResponse<object?>> CheckInParticipantCoreAsync(Guid ownerId, Guid tournamentId, CheckInTournamentRequest? request, bool isAdmin, bool previewOnly)
        {
            request ??= new CheckInTournamentRequest();
            var tour = await _context.Tournaments
                .Include(t => t.Facility)
                .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

            if (tour == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Bảng đấu không tồn tại." };

            // Được điểm danh: Ban tổ chức, Admin, hoặc nhân sự điểm danh (CHECKIN, có tài khoản) của giải còn diễn ra.
            // Trọng tài chỉ nhập tỉ số trận được phân công, không điểm danh
            bool isCheckInStaff = !IsClosed(tour) && await _context.TournamentStaffs.AnyAsync(s => s.TournamentId == tournamentId && s.AccountId == ownerId
                && !s.IsDeleted && s.Role == TournamentStaffRoles.CheckIn);
            if (tour.OrganizerId != ownerId && !isAdmin && !isCheckInStaff)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ Ban tổ chức, Quản trị viên hoặc nhân sự điểm danh của giải mới được điểm danh." };

            Guid targetParticipantId = Guid.Empty;
            (long Window, string Signature)? dynamicQr = null;
            // Trận cần điểm danh: mã QR của trận (TM-...) hoặc matchId khi nhập tay; bỏ trống = trận chưa xong sớm nhất đã xếp ca
            Guid? matchId = request.MatchId;
            string? matchSignature = null;

            if (request.ParticipantId.HasValue)
            {
                targetParticipantId = request.ParticipantId.Value;
            }
            else if (!string.IsNullOrEmpty(request.QrCode))
            {
                var qr = request.QrCode.Trim();
                if (QrTokens.TryParseMatchTicket(qr, out var qrMatchId, out var qrMatchParticipantId, out var qrMatchSignature))
                {
                    targetParticipantId = qrMatchParticipantId;
                    matchId = qrMatchId;
                    matchSignature = qrMatchSignature;
                }
                // Mã động trên vé (TICKETT_..., đổi mỗi 30 giây): kiểm chữ ký sau khi nạp người tham gia
                else if (QrTokens.TryParseDynamic(qr, out var qrKind, out var qrParticipantId, out var qrWindow, out var qrSignature))
                {
                    if (qrKind != QrTokens.TicketKind.Tournament)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Đây không phải vé giải đấu." };
                    targetParticipantId = qrParticipantId;
                    dynamicQr = (qrWindow, qrSignature);
                }
                else if (qr.StartsWith("TOURNAMENT:"))
                {
                    var parts = qr.Split(':');
                    // Format: TOURNAMENT:{tourId}:{participantId}:{userId}
                    if (parts.Length >= 3 && Guid.TryParse(parts[2], out var parsedId))
                    {
                        targetParticipantId = parsedId;
                    }
                }
                else if (Guid.TryParse(qr, out var directGuid))
                {
                    targetParticipantId = directGuid;
                }
                else if (qr.StartsWith(QrTokens.TournamentPrefix + "-", StringComparison.Ordinal))
                {
                    // Mã tĩnh TN-xxxx trên vé
                    targetParticipantId = await _context.TournamentParticipants
                        .Where(p => p.QrCode == qr && p.TournamentId == tournamentId && !p.IsDeleted)
                        .Select(p => p.Id).FirstOrDefaultAsync();
                    if (targetParticipantId == Guid.Empty)
                        return new ApiResponse<object?> { StatusCode = 400, Message = CheckInService.InvalidQrMessage };
                }
                else
                {
                    return new ApiResponse<object?> { StatusCode = 400, Message = CheckInService.InvalidQrMessage };
                }
            }

            if (targetParticipantId == Guid.Empty)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng cung cấp mã QR vé hoặc ID người tham gia (participantId) hợp lệ để điểm danh." };

            using var tx = await _context.Database.BeginTransactionAsync();
            var participant = await _context.TournamentParticipants
                .Include(p => p.User)
                .Include(p => p.Team)
                .Include(p => p.Tournament)
                .FirstOrDefaultAsync(p => p.Id == targetParticipantId && p.TournamentId == tournamentId && !p.IsDeleted);

            if (participant == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy thông tin đăng ký hợp lệ trong bảng đấu này." };

            if (dynamicQr.HasValue && (string.IsNullOrEmpty(participant.QrCode)
                || !QrTokens.VerifyDynamic(participant.Id, participant.QrCode, dynamicQr.Value.Window, dynamicQr.Value.Signature, BookingService.QrSigningKey(_configuration))))
                return new ApiResponse<object?> { StatusCode = 400, Message = CheckInService.ExpiredQrMessage };
            if (matchSignature != null && (string.IsNullOrEmpty(participant.QrCode)
                || !QrTokens.VerifyMatchTicket(matchId!.Value, participant.Id, participant.QrCode, matchSignature, BookingService.QrSigningKey(_configuration))))
                return new ApiResponse<object?> { StatusCode = 400, Message = CheckInService.ExpiredQrMessage };

            // Cùng điều kiện với chủ sân quét QR: đã thanh toán, giải còn diễn ra, trận đã xếp ca, từ 45 phút trước trận, chưa điểm danh trận này
            await CheckInService.LockTournamentParticipantAsync(_context, participant);
            var (checkInMatch, checkInError) = await CheckInService.TournamentMatchCheckInAsync(_context, participant, matchId);
            // Chủ vé + trận để người quét đối chiếu đúng người, đúng trận
            object Ticket(bool? canCheckIn, string? reason) => new
            {
                canCheckIn, reason,
                participantId = participant.Id,
                userId = participant.UserId,
                fullName = participant.User?.FullName,
                avatarUrl = participant.User?.AvatarUrl,
                phone = participant.User?.Phone,
                teamId = participant.TeamId,
                teamName = participant.Team?.Name,
                tournamentId = participant.TournamentId,
                tournamentName = participant.Tournament.Name,
                matchId = checkInMatch?.Id,
                roundName = checkInMatch?.RoundName,
                startTime = checkInMatch?.EffectiveStart == null ? (DateTimeOffset?)null : VietnamTime.ToVietnam(checkInMatch.EffectiveStart.Value),
                courtName = checkInMatch?.CourtSlot?.Court?.Name,
                isCheckedIn = canCheckIn == null,
                checkedInAt = canCheckIn == null ? DateTimeOffset.UtcNow : (DateTimeOffset?)null
            };
            if (previewOnly)
            {
                await tx.RollbackAsync();
                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = checkInError ?? "Vé hợp lệ, bấm Điểm danh để xác nhận.",
                    Data = Ticket(checkInError == null, checkInError)
                };
            }
            if (checkInError != null)
                return new ApiResponse<object?> { StatusCode = 400, Message = checkInError };

            CheckInService.MarkTournamentCheckedIn(_context, participant, checkInMatch!.Id, checkInMatch.CourtSlot!.Court.FacilityId, ownerId);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            // Báo người chơi để màn vé làm mờ mã QR của trận ngay (thông báo là phụ, lỗi không ảnh hưởng điểm danh)
            if (participant.UserId.HasValue)
            {
                try
                {
                    await NotifyTournamentAsync(new[] { participant.UserId.Value }, CheckInService.TournamentCheckedInTitle,
                        $"Bạn đã được điểm danh trận {checkInMatch.RoundName} tại giải \"{tour.Name}\". Mã QR của trận này không còn dùng được.", tour.Id, checkInMatch.Id);
                }
                catch { }
            }

            var displayName = participant.User?.FullName ?? participant.Team?.Name ?? "VĐV";
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Điểm danh thành công cho '{displayName}'.",
                Data = Ticket(null, null)
            };
        }

        #endregion

        #region General & Player Flow

        public async Task<ApiResponse<object?>> GetTournamentsAsync(Guid? facilityId = null, Guid? categoryId = null, string? status = null)
        {
            try
            {
                var query = _context.Tournaments
                    .Include(t => t.Facility)
                    .Where(t => !t.IsDeleted && !t.IsLocked && t.ApprovalStatus == TournamentApprovalStatuses.Approved && t.Purpose != TournamentPurposes.Internal);

                if (facilityId.HasValue)
                {
                    query = query.Where(t => t.FacilityId == facilityId.Value);
                }

                if (categoryId.HasValue)
                {
                    query = query.Where(t => t.CategoryId == categoryId.Value);
                }

                if (!string.IsNullOrEmpty(status) && Enum.TryParse<TournamentStatus>(status, true, out var tourStatus))
                {
                    query = query.Where(t => t.Status == tourStatus);
                }

                // Giải đang mua gói đẩy tin lên đầu
                var promotedIds = PromotionService.ActiveTargetIds(_context, PromotionService.Tournament);
                var promotedSet = (await promotedIds.ToListAsync()).ToHashSet();
                var tours = (await query.OrderByDescending(t => t.Id).ToListAsync())
                    .OrderByDescending(t => promotedSet.Contains(t.Id)).ToList();

                var categoryIds = tours.Select(p => p.CategoryId).Distinct().ToList();
                var categories = await _context.SportCategories
                    .Where(c => categoryIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, c => c.Name);

                var regCounts = await RegisteredCountsAsync(tours);
                var response = tours.Select(t => new TournamentListResponse
                {
                    Id = t.Id,
                    Name = t.Name,
                    Status = t.Status.ToString(),
                    Format = t.Format,
                    Tier = t.Tier, Purpose = t.Purpose, MinRating = t.MinRating, MaxRating = t.MaxRating, MinRatedMatches = t.MinRatedMatches,
                    FacilityId = t.FacilityId,
                    FacilityName = t.Facility?.Name,
                    FacilityAddress = t.Facility?.StreetAddress,
                    CategoryId = t.CategoryId,
                    CategoryName = categories.GetValueOrDefault(t.CategoryId),
                    IsPromoted = promotedSet.Contains(t.Id),
                    StartDate = t.StartDate,
                    EndDate = t.EndDate,
                    RegistrationDeadline = t.RegistrationDeadline,
                    IsFull = IsFull(t, regCounts.GetValueOrDefault(t.Id)),
                    IsRegistrationOpen = IsRegistrationOpen(t, DateTimeOffset.UtcNow) && !IsFull(t, regCounts.GetValueOrDefault(t.Id)),
                    ImageUrl = t.ImageUrl
                }).ToList();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = response };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetTournamentsAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        public async Task<ApiResponse<object?>> GetTournamentDetailAsync(Guid tournamentId, Guid? viewerId = null, bool isAdmin = false)
        {
            try
            {
                var tour = await _context.Tournaments
                    .Include(t => t.Facility)
                    .Include(t => t.Prizes.Where(p => !p.IsDeleted))
                    .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

                if (tour == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };

                var category = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == tour.CategoryId);
                var teamLimits = SportTeamFormats.TournamentLimits(tour.MinTeamSize, tour.MaxTeamSize, category?.MinTeamSize, category?.MaxTeamSize, category?.ScoringRule, category?.Name, category?.SportType);

                var currentParticipants = await _context.TournamentParticipants
                    .CountAsync(p => p.TournamentId == tour.Id && !p.IsDeleted);

                var regCounts = await RegisteredCountsAsync(new[] { tour });
                var response = new TournamentDetailResponse
                {
                    Id = tour.Id,
                    Name = tour.Name,
                    Status = tour.Status.ToString(),
                    Format = tour.Format,
                    Tier = tour.Tier, Purpose = tour.Purpose, MinRating = tour.MinRating, MaxRating = tour.MaxRating, MinRatedMatches = tour.MinRatedMatches,
                    FacilityId = tour.FacilityId,
                    FacilityName = tour.Facility?.Name,
                    FacilityAddress = tour.Facility?.StreetAddress,
                    CategoryId = tour.CategoryId,
                    CategoryName = category?.Name,
                    SportRulesDescription = category?.RulesDescription,
                    SportFormat = SportFormatRules.Parse(tour.SportFormatJson),
                    Scoring = category == null ? null : SportScoringRules.Limits(SportFormatRules.ForTournament(tour.SportFormatJson, category.ScoringRule, category.Name)),
                    CategoryType = tour.CategoryType.ToString(),
                    CategoryTypeName = GetCategoryTypeName(tour.CategoryType),
                    RegistrationGuide = GetRegistrationGuide(tour.CategoryType),
                    MaxParticipants = tour.MaxParticipants,
                    RegisteredCount = regCounts.GetValueOrDefault(tour.Id),
                    MinTeamSize = tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS ? teamLimits.Min : null,
                    MaxTeamSize = tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS ? teamLimits.Max : null,
                    CurrentParticipants = currentParticipants,
                    EntryFee = tour.EntryFee,
                    StartDate = tour.StartDate,
                    EndDate = tour.EndDate,
                    RegistrationDeadline = tour.RegistrationDeadline,
                    IsFull = IsFull(tour, regCounts.GetValueOrDefault(tour.Id)),
                    IsRegistrationOpen = IsRegistrationOpen(tour, DateTimeOffset.UtcNow) && !IsFull(tour, regCounts.GetValueOrDefault(tour.Id)),
                    ImageUrl = tour.ImageUrl,
                    Rules = tour.Rules,
                    RulesFileUrl = tour.RulesFileUrls.FirstOrDefault(),
                    RulesFileUrls = tour.RulesFileUrls,
                    // Hợp đồng thuê sân: chỉ Admin, Ban tổ chức, chủ sân của cơ sở được xem
                    ContractFileUrl = isAdmin || (viewerId.HasValue && (viewerId == tour.OrganizerId || viewerId == tour.Facility?.OwnerId)) ? tour.ContractFileUrl : null,
                    Documents = TournamentDocuments.ToResponse(TournamentDocuments.Read(tour.DocumentsJson, tour.RulesFileUrls, tour.ContractFileUrl),
                        isAdmin || (viewerId.HasValue && (viewerId == tour.OrganizerId || viewerId == tour.Facility?.OwnerId))),
                    DefaultBracketFormat = tour.DefaultBracketFormat,
                    OrganizerId = tour.OrganizerId,
                    OrganizerName = await _context.Accounts.AsNoTracking().Where(a => a.Id == tour.OrganizerId).Select(a => a.FullName).FirstOrDefaultAsync(),
                    ApprovalStatus = tour.ApprovalStatus,
                    ApprovalNote = tour.ApprovalNote,
                    OwnerApprovedAt = tour.OwnerApprovedAt,
                    OwnerNote = tour.OwnerNote,
                    RequestedSchedule = ParseRequestedSchedule(tour.RequestedScheduleJson),
                    ApprovalDeadline = tour.ApprovalDeadline,
                    CourtRentHeld = await _context.TournamentCourtRentals.Where(r => r.TournamentId == tour.Id && !r.IsDeleted && r.Status == TournamentRentalStatuses.Held).SumAsync(r => (decimal?)r.Amount) ?? 0,
                    Prizes = tour.Prizes.Select(pr => new TournamentPrizeResponse
                    {
                        Id = pr.Id,
                        Position = pr.Position,
                        RewardAmount = pr.RewardAmount
                    }).ToList()
                };

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = response };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetTournamentDetailAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        public async Task<ApiResponse<object?>> GetTournamentParticipantsAsync(Guid tournamentId, Guid? currentUserId = null, bool isAdmin = false)
        {
            try
            {
                var tour = await _context.Tournaments
                    .Include(t => t.Facility)
                    .FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);

                if (tour == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };

                var participants = await _context.TournamentParticipants
                    .Include(p => p.User)
                    .Include(p => p.Team!).ThenInclude(t => t.Members!).ThenInclude(m => m.Account!)
                    .Where(p => p.TournamentId == tournamentId && !p.IsDeleted)
                    .ToListAsync();

                // Số điện thoại và mã QR check-in chỉ cho chủ sân của giải / Admin, hoặc chính người đó (và đồng đội cùng đội)
                bool organizer = isAdmin || (currentUserId.HasValue && tour.OrganizerId == currentUserId.Value);
                var myTeamIds = currentUserId.HasValue
                    ? participants.Where(p => p.UserId == currentUserId.Value && p.TeamId.HasValue).Select(p => p.TeamId!.Value).ToHashSet()
                    : new HashSet<Guid>();
                bool CanSee(Guid? userId, Guid? teamId) => organizer || (currentUserId.HasValue && userId == currentUserId.Value)
                    || (teamId.HasValue && myTeamIds.Contains(teamId.Value));
                // Điểm danh theo từng trận: isCheckedIn = đã điểm danh trận hiện tại của đấu thủ / đội
                var matchTickets = await TournamentMatchTickets.LoadAsync(_context,
                    participants.Select(p => new TournamentMatchTickets.TicketOwner(p.Id, p.TournamentId, p.TeamId, p.QrCode, p.PaymentStatus, tour.Status)).ToList(),
                    BookingService.QrSigningKey(_configuration));

                var response = participants.Select(p => new TournamentParticipantResponse
                {
                    ParticipantId = p.Id,
                    TournamentId = p.TournamentId,
                    UserId = p.UserId,
                    FullName = p.User?.FullName,
                    Username = p.User?.Username,
                    Phone = CanSee(p.UserId, p.TeamId) ? p.User?.Phone : null,
                    AvatarUrl = p.User?.AvatarUrl,
                    TeamId = p.TeamId,
                    TeamName = p.Team?.Name,
                    PaymentStatus = p.PaymentStatus.ToString(),
                    QrCode = organizer || (currentUserId.HasValue && p.UserId == currentUserId.Value) ? p.QrCode : null,
                    IsCheckedIn = TournamentMatchTickets.CurrentMatchCheckedIn(matchTickets[p.Id]),
                    TeamMembers = p.Team?.Members?.Where(m => !m.IsDeleted).Select(m => new TeamMemberResponse
                    {
                        AccountId = m.AccountId,
                        FullName = m.Account?.FullName ?? "",
                        Phone = CanSee(m.AccountId, p.TeamId) ? m.Account?.Phone : null,
                        AvatarUrl = m.Account?.AvatarUrl,
                        JoinedAt = m.JoinedAt
                    }).ToList() ?? new List<TeamMemberResponse>()
                }).ToList();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = response };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetTournamentParticipantsAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        public Task<ApiResponse<object?>> RegisterTournamentAsync(Guid userId, Guid tournamentId, Guid? teamId) =>
            RegisterCoreAsync(userId, tournamentId, teamId, viaInvitation: false);

        /// <param name="viaInvitation">Người được mời chấp nhận lời mời vào giải nội bộ</param>
        private async Task<ApiResponse<object?>> RegisterCoreAsync(Guid userId, Guid tournamentId, Guid? teamId, bool viaInvitation)
        {
            var tour = await _tourRepo.GetByIdAsync(tournamentId);
            if (tour == null || tour.IsDeleted)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };

            if (tour.IsLocked)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Giải đấu đang bị Quản trị viên tạm khóa, chưa thể đăng ký." };
            if (tour.ApprovalStatus != TournamentApprovalStatuses.Approved)
                return new ApiResponse<object?> { StatusCode = 400, Message = tour.ApprovalStatus == TournamentApprovalStatuses.Rejected
                    ? "Yêu cầu tổ chức giải đã bị từ chối, giải không nhận đăng ký."
                    : "Giải đấu đang chờ Quản trị viên duyệt, chưa nhận đăng ký." };
            // Giải nội bộ: chỉ tham gia qua lời mời (Ban tổ chức được tự đăng ký); giải khác: Ban tổ chức không tự đăng ký giải của mình
            bool isOrganizer = tour.OrganizerId == userId;
            if (tour.Purpose == TournamentPurposes.Internal && !isOrganizer && !viaInvitation)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Đây là giải nội bộ, chỉ tham gia được qua lời mời của Ban tổ chức." };
            if (tour.Purpose != TournamentPurposes.Internal && isOrganizer)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Ban tổ chức không tự đăng ký thi đấu giải của mình (chỉ giải nội bộ mới cho phép)." };
            if (await OnboardingRules.IsMissingAsync(_context, userId))
                return new ApiResponse<object?> { StatusCode = 403, Message = OnboardingRules.NotCompletedMessage }.WithError(ErrorCodes.OnboardingRequired);

            // 2. Kiểm tra trạng thái giải đấu
            if (tour.Status != TournamentStatus.OPEN)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu không ở trạng thái mở đăng ký (đã chốt danh sách hoặc đã diễn ra)." };
            if (tour.RegistrationDeadline.HasValue && DateTimeOffset.UtcNow > tour.RegistrationDeadline)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Đã hết hạn đăng ký giải đấu ({VietnamTime.Format(tour.RegistrationDeadline.Value)})." };

            // 3. Kiểm tra thể thức thi đấu (Đấu đơn / Đấu đội cố định / Đôi ngẫu nhiên)
            if (tour.CategoryType == TournamentCategoryType.SINGLES)
            {
                if (teamId.HasValue)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "Bảng đấu đơn (SINGLES) chỉ dành cho cá nhân đăng ký tham gia. Vui lòng không chọn Đội!"
                    };
                }

                // Kiểm tra cá nhân đăng ký trùng
                var alreadyJoined = await _context.TournamentParticipants
                    .AnyAsync(p => p.TournamentId == tournamentId && p.UserId == userId && !p.IsDeleted);
                if (alreadyJoined)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Bạn đã đăng ký tham gia bảng đấu này rồi!" };
            }
            else if (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS)
            {
                if (!teamId.HasValue)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "Bảng đấu này là thể thức đấu đội / đôi cố định (PREMADE_TEAMS). Vui lòng chọn hoặc tạo Đội (teamId) để đại diện tham gia!"
                    };
                }

                // Kiểm tra Team có tồn tại không
                var team = await _context.Teams
                    .Include(t => t.Members)
                    .FirstOrDefaultAsync(t => t.Id == teamId.Value && !t.IsDeleted);

                if (team == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Đội được chọn không tồn tại." };
                if (team.IsAutoGenerated)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đội ghép cặp tự động của giải không dùng để đăng ký giải khác. Hãy tạo đội mới." };

                if (team.IsLocked)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Đội của bạn đang bị Quản trị viên khóa, không thể đăng ký giải đấu." + (string.IsNullOrEmpty(team.LockedReason) ? "" : $" Lý do: {team.LockedReason}") };

                // Đội chỉ đăng ký giải đúng môn đã khai khi tạo đội
                if (team.SportCategoryId == null)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đội chưa khai môn và trình độ. Đội trưởng hãy cập nhật thông tin đội trước khi đăng ký giải." }
                        .WithError(ErrorCodes.TeamSportRequired, new { teamId = team.Id });
                if (team.SportCategoryId != tour.CategoryId)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đội không cùng môn với giải đấu này." };

                // Kiểm tra người đăng ký có thuộc đội này không
                var isTeamMember = team.CreatedById == userId || team.Members.Any(m => m.AccountId == userId && !m.IsDeleted);
                if (!isTeamMember)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 403,
                        Message = "Bạn không phải là đội trưởng hoặc thành viên của đội này, không thể đại diện đội đăng ký!"
                    };
                }
                // Chỉ đội trưởng được đăng ký giải cho cả đội; thành viên không có bước xác nhận
                if (team.CreatedById != userId)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ đội trưởng mới được đăng ký giải cho đội." };

                var sizeError = await TeamSizeErrorAsync(tour, team);
                if (sizeError != null) return new ApiResponse<object?> { StatusCode = 400, Message = sizeError };

                // Kiểm tra đội này đã đăng ký bảng này chưa
                var teamAlreadyJoined = await _context.TournamentParticipants
                    .AnyAsync(p => p.TournamentId == tournamentId && p.TeamId == teamId.Value && !p.IsDeleted);
                if (teamAlreadyJoined)
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Đội '{team.Name}' đã đăng ký tham gia bảng đấu này rồi!" };
            }
            else if (tour.CategoryType == TournamentCategoryType.RANDOM_DOUBLES)
            {
                if (teamId.HasValue)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Bảng đấu ghép đôi ngẫu nhiên bắt buộc phải đăng ký cá nhân! (BTC sẽ chia cặp sau khi chốt danh sách)." };

                // Đã bốc thăm ghép cặp thì chốt danh sách: người đăng ký sau sẽ không có cặp
                if (await _context.TournamentParticipants.AnyAsync(p => p.TournamentId == tournamentId && !p.IsDeleted && p.TeamId.HasValue))
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Bảng đấu đã bốc thăm ghép cặp, không nhận đăng ký thêm." };

                var alreadyJoined = await _context.TournamentParticipants
                    .AnyAsync(p => p.TournamentId == tournamentId && p.UserId == userId && !p.IsDeleted);
                if (alreadyJoined)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Bạn đã đăng ký tham gia bảng đấu này rồi!" };
            }

            // Mọi người thi đấu phải có Elo cá nhân của môn (đã làm khảo sát toàn diện): đăng ký theo đội thì cả đội
            var competitorIds = tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS && teamId.HasValue
                ? await _context.TeamMembers.AsNoTracking().Where(m => m.TeamId == teamId.Value && !m.IsDeleted).Select(m => m.AccountId).ToListAsync()
                : new List<Guid> { userId };
            var missing = await SportRatingHelper.MissingPersonalAsync(_context, competitorIds, tour.CategoryId);
            if (missing.Count > 0)
            {
                var names = await _context.Accounts.AsNoTracking().Where(a => missing.Contains(a.Id)).Select(a => a.FullName).ToListAsync();
                return new ApiResponse<object?>
                {
                    StatusCode = 403,
                    Message = (missing.Contains(userId) && missing.Count == 1 ? "Bạn chưa có Elo môn này. " : $"Chưa có Elo môn này: {string.Join(", ", names)}. ") + SportRatingHelper.MissingRatingMessage
                }.WithError(ErrorCodes.RatingRequired, new { sportCategoryId = tour.CategoryId, missingUserIds = missing });
            }

            // Bán chuyên / Chuyên nghiệp: kiểm tra điều kiện Elo (ao làng không xét)
            var ratingError = await CheckRatingLimitAsync(tour, userId, teamId);
            if (ratingError != null) return new ApiResponse<object?> { StatusCode = 400, Message = ratingError };

            // 4. Kiểm tra giới hạn số lượng (MaxParticipants) - Chống overbooking
            if (tour.MaxParticipants > 0)
            {
                int currentCount;
                if (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS)
                {
                    // Với thể thức đấu đội/đôi, số lượng tính theo số Đội tham gia
                    currentCount = await _context.TournamentParticipants
                        .Where(p => p.TournamentId == tournamentId && !p.IsDeleted)
                        .Select(p => p.TeamId ?? p.Id)
                        .Distinct()
                        .CountAsync();
                }
                else
                {
                    currentCount = await _context.TournamentParticipants
                        .CountAsync(p => p.TournamentId == tournamentId && !p.IsDeleted);
                }

                if (currentCount >= tour.MaxParticipants)
                {
                    var label = (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS) ? "đội" : "người";
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Bảng đấu đã đủ số lượng {label} đăng ký tối đa!" };
                }
            }

            // 5. Kiểm tra số dư ví
            var wallet = await _walletRepo.GetOrCreateWalletAsync(userId);
            if (tour.EntryFee > 0 && wallet.Balance < tour.EntryFee)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = $"Số dư ví không đủ. Cần {tour.EntryFee:N0} Điểm nhưng số dư hiện tại là {wallet.Balance:N0} Điểm."
                };
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Khóa dòng bảng đấu: các lượt đăng ký cùng lúc xếp hàng, rồi kiểm tra lại trùng / đủ suất (tránh vượt MaxParticipants)
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = {tournamentId} FOR UPDATE");
                // Đọc lại sau khi khóa: giải vừa bị hủy / xóa / chốt sổ thì không giữ thêm lệ phí
                var fresh = await _context.Tournaments.AsNoTracking().Where(t => t.Id == tournamentId).Select(t => new { t.Status, t.IsDeleted }).FirstAsync();
                if (fresh.IsDeleted || fresh.Status != TournamentStatus.OPEN)
                {
                    await tx.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu không ở trạng thái mở đăng ký (đã chốt danh sách hoặc đã diễn ra)." };
                }
                bool duplicate = tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS && teamId.HasValue
                    ? await _context.TournamentParticipants.AnyAsync(p => p.TournamentId == tournamentId && p.TeamId == teamId.Value && !p.IsDeleted)
                    : await _context.TournamentParticipants.AnyAsync(p => p.TournamentId == tournamentId && p.UserId == userId && !p.IsDeleted);
                if (duplicate)
                {
                    await tx.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = teamId.HasValue ? "Đội đã đăng ký tham gia bảng đấu này rồi!" : "Bạn đã đăng ký tham gia bảng đấu này rồi!" };
                }
                // Mỗi người chỉ thi đấu cho 1 đội trong 1 bảng đấu: có thành viên đã ở trong bảng (qua đội khác) thì đội không đăng ký được
                if (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS && teamId.HasValue)
                {
                    var rosterIds = await _context.TeamMembers.Where(m => m.TeamId == teamId.Value && !m.IsDeleted).Select(m => m.AccountId).ToListAsync();
                    rosterIds.AddRange(await _context.Teams.Where(t => t.Id == teamId.Value).Select(t => t.CreatedById).ToListAsync());
                    rosterIds.Add(userId);
                    var taken = await _context.TournamentParticipants.AsNoTracking()
                        .Where(p => p.TournamentId == tournamentId && !p.IsDeleted && p.UserId != null && rosterIds.Contains(p.UserId.Value))
                        .Select(p => new { p.UserId, Name = p.User!.FullName, TeamName = p.Team != null ? p.Team.Name : null })
                        .Distinct().ToListAsync();
                    if (taken.Count > 0)
                    {
                        await tx.RollbackAsync();
                        var who = string.Join(", ", taken.Select(t => t.TeamName == null ? t.Name : $"{t.Name} (đội {t.TeamName})"));
                        return new ApiResponse<object?> { StatusCode = 400, Message = $"Mỗi người chỉ thi đấu cho 1 đội trong một bảng đấu. {who} đã đăng ký bảng đấu này nên đội chưa đăng ký được." };
                    }
                }
                if (tour.MaxParticipants > 0)
                {
                    int lockedCount = tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS
                        ? await _context.TournamentParticipants.Where(p => p.TournamentId == tournamentId && !p.IsDeleted).Select(p => p.TeamId ?? p.Id).Distinct().CountAsync()
                        : await _context.TournamentParticipants.CountAsync(p => p.TournamentId == tournamentId && !p.IsDeleted);
                    if (lockedCount >= tour.MaxParticipants)
                    {
                        await tx.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 400, Message = $"Bảng đấu đã đủ số lượng {(tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS ? "đội" : "người")} đăng ký tối đa!" };
                    }
                }

                // Khóa ví và kiểm tra lại số dư (tránh 2 request cùng lúc cùng trừ tiền)
                wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(userId);
                if (tour.EntryFee > 0 && wallet.Balance < tour.EntryFee)
                {
                    await tx.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Số dư ví không đủ. Cần {tour.EntryFee:N0} Điểm nhưng số dư hiện tại là {wallet.Balance:N0} Điểm." };
                }

                // Trừ Balance và đóng băng vào FrozenBalance
                if (tour.EntryFee > 0)
                {
                    wallet.Balance -= tour.EntryFee;
                    wallet.FrozenBalance += tour.EntryFee;
                    _context.Wallets.Update(wallet);

                    _context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(),
                        WalletId = wallet.Id,
                        Type = TransactionType.FREEZE,
                        Amount = tour.EntryFee,
                        ReferenceId = tournamentId,
                        Status = "SUCCESS",
                        CreatedAt = DateTimeOffset.UtcNow
                    });
                }

                Guid callerParticipantId = Guid.Empty;

                if (tour.CategoryType == TournamentCategoryType.PREMADE_TEAMS && teamId.HasValue)
                {
                    var team = await _context.Teams
                        .Include(t => t.Members)
                        .FirstOrDefaultAsync(t => t.Id == teamId.Value && !t.IsDeleted);

                    var memberIds = team?.Members.Where(m => !m.IsDeleted).Select(m => m.AccountId).ToList() ?? new List<Guid>();
                    if (team != null && !memberIds.Contains(team.CreatedById))
                        memberIds.Insert(0, team.CreatedById);
                    if (!memberIds.Contains(userId))
                        memberIds.Add(userId);
                    memberIds = memberIds.Distinct().ToList();

                    foreach (var memberId in memberIds)
                    {
                        var pId = Guid.NewGuid();
                        if (memberId == userId) callerParticipantId = pId;

                        var mQr = QrTokens.New(QrTokens.TournamentPrefix);
                        _context.TournamentParticipants.Add(new TournamentParticipant
                        {
                            Id = pId,
                            TournamentId = tournamentId,
                            UserId = memberId,
                            TeamId = teamId.Value,
                            PaymentStatus = PaymentStatus.PAID,
                            QrCode = mQr,
                            IsCheckedIn = false,
                            IsDeleted = false
                        });
                    }

                    if (callerParticipantId == Guid.Empty)
                        callerParticipantId = Guid.NewGuid();
                }
                else
                {
                    callerParticipantId = Guid.NewGuid();
                    var soloQr = QrTokens.New(QrTokens.TournamentPrefix);
                    var participant = new TournamentParticipant
                    {
                        Id = callerParticipantId,
                        TournamentId = tournamentId,
                        UserId = userId,
                        TeamId = null,
                        PaymentStatus = PaymentStatus.PAID,
                        QrCode = soloQr,
                        IsCheckedIn = false,
                        IsDeleted = false
                    };
                    _context.TournamentParticipants.Add(participant);
                }

                ActivityLog.Add(_context, userId, ActivityLog.RegisterTournament, tour.CategoryId, tour.FacilityId, tour.Id, tour.StartDate);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                await NotifyTournamentAsync(new[] { userId }, "Đăng ký giải đấu thành công",
                    $"Bạn đã đăng ký {tour.Name}." + (tour.EntryFee > 0 ? $" Lệ phí {tour.EntryFee:N0} Điểm đang được tạm giữ trong ví." : ""), tour.Id);
                if (tour.OrganizerId != userId)
                {
                    var registrantName = await _context.Accounts.Where(a => a.Id == userId).Select(a => a.FullName).FirstOrDefaultAsync();
                    await NotifyTournamentAsync(new[] { tour.OrganizerId }, "Có đăng ký giải đấu mới",
                        $"{registrantName} vừa đăng ký {tour.Name}" + (teamId.HasValue ? " theo đội." : "."), tour.Id);
                }

                await SendTournamentTicketEmailsAsync(tournamentId, callerParticipantId, teamId);
                var qrCode = await _context.TournamentParticipants.Where(p => p.Id == callerParticipantId).Select(p => p.QrCode).FirstOrDefaultAsync();

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = "Đăng ký tham gia giải đấu thành công.",
                    Data = new
                    {
                        participantId = callerParticipantId,
                        tournamentId = tour.Id,
                        tournamentName = tour.Name,
                        entryFee = tour.EntryFee,
                        qrCode,
                        paymentStatus = PaymentStatus.PAID.ToString()
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "RegisterTournamentAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        /// <summary>
        /// Gửi email vé kèm mã QR cho VĐV vừa đăng ký (đăng ký theo đội: mọi thành viên đội, mỗi người 1 vé); chỉ email đã xác thực.
        /// Lỗi SMTP không làm hỏng nghiệp vụ
        /// </summary>
        private async Task SendTournamentTicketEmailsAsync(Guid tournamentId, Guid callerParticipantId, Guid? teamId)
        {
            if (!_emailSender.IsConfigured) return;
            var tickets = await _context.TournamentParticipants.AsNoTracking()
                .Where(p => p.TournamentId == tournamentId && !p.IsDeleted && p.QrCode != null
                    && (p.Id == callerParticipantId || (teamId != null && p.TeamId == teamId)) && p.User!.IsEmailVerified)
                .Select(p => new
                {
                    p.User!.Email, p.User.FullName, p.QrCode, TeamName = p.Team != null ? p.Team.Name : null,
                    Tournament = p.Tournament.Name, Facility = p.Tournament.Facility.Name, p.Tournament.StartDate
                })
                .ToListAsync();
            foreach (var t in tickets)
            {
                var details = new List<(string, string)> { ("Giải đấu", t.Tournament), ("Cụm sân", t.Facility) };
                if (t.StartDate.HasValue) details.Add(("Ngày bắt đầu", $"{VietnamTime.ToVietnam(t.StartDate.Value):dd/MM/yyyy}"));
                if (!string.IsNullOrEmpty(t.TeamName)) details.Add(("Đội", t.TeamName));
                await TicketEmail.SendAsync(_emailSender, _logger, t.Email, t.FullName, "Vé giải đấu SportNexus",
                    "Bạn đã đăng ký giải đấu thành công. Dùng mã QR này để điểm danh trước mỗi trận:", details, t.QrCode);
            }
        }

        public async Task<ApiResponse<object?>> GetQrTicketAsync(Guid userId, Guid tournamentId)
        {
            try
            {
                var participant = await _context.TournamentParticipants
                    .Include(p => p.User)
                    .Include(p => p.Team)
                    .Include(p => p.Tournament).ThenInclude(t => t.Facility)
                    // Mỗi thành viên đội có vé riêng (cùng giải, cùng đội, khác userId): chỉ trả vé của chính người đăng nhập
                    .FirstOrDefaultAsync(p => p.TournamentId == tournamentId && p.UserId == userId && !p.IsDeleted);

                if (participant == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Bạn chưa đăng ký tham gia giải đấu này hoặc vé đã bị hủy." };

                if (string.IsNullOrEmpty(participant.QrCode))
                {
                    participant.QrCode = QrTokens.New(QrTokens.TournamentPrefix);
                    await _context.SaveChangesAsync();
                }
                // Mã tĩnh cố định theo vé (không đổi theo thời gian); mỗi trận có thêm 1 mã riêng để điểm danh trận đó
                var qrCode = participant.QrCode;
                var matches = (await TournamentMatchTickets.LoadAsync(_context,
                    new[] { new TournamentMatchTickets.TicketOwner(participant.Id, participant.TournamentId, participant.TeamId, qrCode, participant.PaymentStatus, participant.Tournament.Status) },
                    BookingService.QrSigningKey(_configuration)))[participant.Id];

                var ticket = new TournamentQrTicketResponse
                {
                    TournamentId = participant.TournamentId,
                    TournamentName = participant.Tournament.Name,
                    CategoryType = participant.Tournament.CategoryType.ToString(),
                    FacilityId = participant.Tournament.FacilityId,
                    FacilityName = participant.Tournament.Facility?.Name ?? "",
                    FacilityAddress = participant.Tournament.Facility?.StreetAddress,
                    ParticipantId = participant.Id,
                    UserId = userId,
                    FullName = participant.User?.FullName ?? "",
                    TeamName = participant.Team?.Name,
                    QrCode = qrCode,
                    IsCheckedIn = TournamentMatchTickets.CurrentMatchCheckedIn(matches),
                    PaymentStatus = participant.PaymentStatus.ToString(),
                    TournamentStatus = participant.Tournament.Status.ToString(),
                    Matches = matches
                };

                return new ApiResponse<object?> { StatusCode = 200, Message = "Lấy mã QR vé tham dự thành công.", Data = ticket };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetQrTicketAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        /// <summary>Lý do không cho người chơi rút đăng ký theo trạng thái bảng đấu; null = được rút</summary>
        private static string? WithdrawBlockedMessage(TournamentStatus status) => status switch
        {
            TournamentStatus.OPEN => null,
            TournamentStatus.IN_PROGRESS => "Giải đã chốt sổ, không được rút.",
            _ => "Không thể hủy đăng ký vì giải đấu đã chốt sơ đồ nhánh hoặc đang diễn ra."
        };

        public async Task<ApiResponse<object?>> CancelRegistrationAsync(Guid userId, Guid tournamentId)
        {
            var participant = await _context.TournamentParticipants
                .Include(p => p.Tournament)
                .Include(p => p.Team)
                .FirstOrDefaultAsync(p => p.TournamentId == tournamentId && p.UserId == userId && !p.IsDeleted);

            if (participant == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy thông tin đăng ký giải đấu của bạn." };

            var tour = participant.Tournament;
            var blocked = WithdrawBlockedMessage(tour.Status);
            if (blocked != null) return new ApiResponse<object?> { StatusCode = 400, Message = blocked };

            // Bảng ghép đôi ngẫu nhiên: đã bốc thăm (2 người thành 1 cặp) thì không tự hủy được nữa, BTC xử lý
            if (tour.CategoryType == TournamentCategoryType.RANDOM_DOUBLES && participant.TeamId.HasValue)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Bảng đấu đã bốc thăm ghép cặp, không thể tự hủy đăng ký. Vui lòng liên hệ Ban tổ chức." };

            // Đăng ký theo đội: chỉ đội trưởng hoặc người đã trả lệ phí được hủy cho cả đội
            var teamUserIds = new List<Guid> { userId };
            if (participant.TeamId.HasValue)
            {
                teamUserIds = await _context.TournamentParticipants
                    .Where(p => p.TournamentId == tournamentId && p.TeamId == participant.TeamId.Value && !p.IsDeleted && p.UserId != null)
                    .Select(p => p.UserId!.Value).ToListAsync();
                bool isCaptain = participant.Team?.CreatedById == userId;
                bool isPayer = (await HeldFeesAsync(tournamentId, new[] { userId })).Count > 0;
                if (!isCaptain && !isPayer)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ đội trưởng hoặc người đã đóng lệ phí mới được hủy đăng ký cho cả đội." };
            }

            // Rút trước hạn đăng ký: hoàn 100% lệ phí. Sau hạn: vẫn rút được nhưng không hoàn (lệ phí chuyển cho chủ sân khi giải kết thúc)
            bool afterDeadline = tour.RegistrationDeadline.HasValue && DateTimeOffset.UtcNow > tour.RegistrationDeadline;

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Khóa dòng bảng đấu rồi kiểm tra lại: rút đăng ký không chen giữa lúc sinh sơ đồ / hủy giải (tránh hoàn phí 2 lần)
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = {tournamentId} FOR UPDATE");
                blocked = WithdrawBlockedMessage(await _context.Tournaments.AsNoTracking().Where(t => t.Id == tournamentId).Select(t => t.Status).FirstAsync());
                if (blocked != null)
                {
                    await tx.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = blocked };
                }

                // Hoàn đúng ví đã trả (theo giao dịch FREEZE của bảng đấu), không hoàn vào ví người bấm hủy
                decimal refunded = afterDeadline ? 0 : await RefundHeldFeesAsync(tournamentId, teamUserIds);

                // Nếu là đấu đội, hủy tất cả thành viên của đội trong bảng đấu này
                if (participant.TeamId.HasValue)
                {
                    var teamParticipants = await _context.TournamentParticipants
                        .Where(p => p.TournamentId == tournamentId && p.TeamId == participant.TeamId.Value && !p.IsDeleted)
                        .ToListAsync();
                    foreach (var tp in teamParticipants)
                    {
                        tp.IsDeleted = true;
                        if (!afterDeadline) tp.PaymentStatus = PaymentStatus.REFUNDED;
                        tp.QrCode = null;
                    }
                    _context.TournamentParticipants.UpdateRange(teamParticipants);
                }
                else
                {
                    participant.IsDeleted = true;
                    if (!afterDeadline) participant.PaymentStatus = PaymentStatus.REFUNDED;
                    participant.QrCode = null;
                    _context.TournamentParticipants.Update(participant);
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = afterDeadline && tour.EntryFee > 0
                        ? "Đã hủy đăng ký. Đã quá hạn đăng ký nên lệ phí không được hoàn."
                        : "Hủy đăng ký và hoàn lệ phí thành công.",
                    Data = new { refundedAmount = refunded }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "CancelRegistrationAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        public async Task<ApiResponse<object?>> GetMyRegistrationsAsync(Guid userId)
        {
            try
            {
                var myTeamIds = await _context.TeamMembers
                    .Where(tm => tm.AccountId == userId && !tm.IsDeleted)
                    .Select(tm => tm.TeamId)
                    .ToListAsync();

                var registrations = await _context.TournamentParticipants
                    .Include(p => p.Tournament).ThenInclude(t => t.Facility)
                    .Include(p => p.Team)
                    .Where(p => (p.UserId == userId || (p.TeamId.HasValue && myTeamIds.Contains(p.TeamId.Value))) && !p.IsDeleted)
                    .OrderByDescending(p => p.Id)
                    .ToListAsync();

                var regCounts = await RegisteredCountsAsync(registrations.Select(p => p.Tournament));
                var matchTickets = await TournamentMatchTickets.LoadAsync(_context,
                    registrations.Select(p => new TournamentMatchTickets.TicketOwner(p.Id, p.TournamentId, p.TeamId, p.QrCode, p.PaymentStatus, p.Tournament.Status)).ToList(),
                    BookingService.QrSigningKey(_configuration));
                var result = registrations.Select(p => new MyTournamentRegistrationResponse
                {
                    ParticipantId = p.Id,
                    TournamentId = p.TournamentId,
                    TournamentName = p.Tournament.Name,
                    CategoryType = p.Tournament.CategoryType.ToString(),
                    FacilityId = p.Tournament.FacilityId,
                    FacilityName = p.Tournament.Facility?.Name ?? "",
                    EntryFee = p.Tournament.EntryFee,
                    PaymentStatus = p.PaymentStatus.ToString(),
                    TournamentStatus = p.Tournament.Status.ToString(),
                    QrCode = p.QrCode,
                    IsCheckedIn = TournamentMatchTickets.CurrentMatchCheckedIn(matchTickets[p.Id]),
                    // Mã từng trận chỉ trên vé của chính người đăng nhập (dòng của đồng đội không trả)
                    Matches = p.UserId == userId ? matchTickets[p.Id] : new List<MyTicketMatchResponse>(),
                    TeamId = p.TeamId,
                    TeamName = p.Team?.Name,
                    StartDate = p.Tournament.StartDate,
                    EndDate = p.Tournament.EndDate,
                    RegistrationDeadline = p.Tournament.RegistrationDeadline,
                    IsFull = IsFull(p.Tournament, regCounts.GetValueOrDefault(p.Tournament.Id)),
                    IsRegistrationOpen = IsRegistrationOpen(p.Tournament, DateTimeOffset.UtcNow) && !IsFull(p.Tournament, regCounts.GetValueOrDefault(p.Tournament.Id)),
                    ImageUrl = p.Tournament.ImageUrl
                }).ToList();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = result };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetMyRegistrationsAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        #endregion

        #region Match & Bracket

        public async Task<ApiResponse<object?>> GetBracketAsync(Guid tournamentId)
        {
            var bracket = await _bracketRepo.GetFullBracketAsync(tournamentId);
            var officials = await LoadOfficialsAsync(_context, bracket.Select(m => m.Id).ToList());
            var tour = await _context.Tournaments.Where(t => t.Id == tournamentId).Select(t => new { t.SportFormatJson, t.CategoryId }).FirstOrDefaultAsync();
            int minPresent = SportFormatRules.MinPresent(tour?.SportFormatJson);
            var presence = await TournamentMatchTickets.PresenceAsync(_context, bracket
                .Select(m => new TournamentMatchTickets.MatchSides(m.Id, m.Participant1Id, m.Participant1?.TeamId, m.Participant2Id, m.Participant2?.TeamId, minPresent)).ToList());
            var predictions = await SportRatingHelper.PredictAsync(_context, bracket, tour?.CategoryId ?? Guid.Empty);
            var result = bracket.Select(m => new
            {
                m.Id,
                m.MatchIndex,
                m.Stage,
                m.GroupName,
                m.ResultType,
                m.ScoredByReferee,
                m.RoundName,
                m.Status,
                m.CourtSlotId,
                StartTime = m.EffectiveStart,
                EndTime = m.EffectiveEnd,
                CourtId = m.CourtSlot?.CourtId,
                CourtName = m.CourtSlot?.Court?.Name,
                FacilityName = m.CourtSlot?.Court?.Facility?.Name,
                LiveState = LiveState(m), m.CalledAt, m.StartedAt, m.PlannedStartTime,
                P1 = m.Participant1?.Team?.Name ?? m.Participant1?.User?.FullName ?? "TBD",
                P2 = m.Participant2?.Team?.Name ?? m.Participant2?.User?.FullName ?? "TBD",
                Winner = m.Winner?.Team?.Name ?? m.Winner?.User?.FullName,
                Scores = m.Scores.OrderBy(s => s.SetNumber).Select(s => new { s.SetNumber, s.ScoreP1, s.ScoreP2, IsTiebreak = s.SetNumber == SportScoringRules.TiebreakSetNumber }),
                Officials = officials.GetValueOrDefault(m.Id) ?? new List<MatchOfficialResponse>(),
                // Có mặt của từng bên ở trận này (điểm danh theo trận)
                Participant1CheckedIn = presence.GetValueOrDefault(m.Id).P1,
                Participant2CheckedIn = presence.GetValueOrDefault(m.Id).P2,
                Prediction = predictions.GetValueOrDefault(m.Id)
            });
            return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = result };
        }

        public async Task<ApiResponse<object?>> GetMatchDetailAsync(Guid matchId, Guid? currentUserId = null, bool isAdmin = false)
        {
            try
            {
                var match = await _context.BracketMatches
                    .Include(m => m.Tournament)
                    .Include(m => m.Participant1!).ThenInclude(p => p.User!)
                    .Include(m => m.Participant1!).ThenInclude(p => p.Team!)
                    .Include(m => m.Participant2!).ThenInclude(p => p.User!)
                    .Include(m => m.Participant2!).ThenInclude(p => p.Team!)
                    .Include(m => m.Winner!).ThenInclude(p => p.User!)
                    .Include(m => m.Winner!).ThenInclude(p => p.Team!)
                    .Include(m => m.Scores)
                    .Include(m => m.CourtSlot!).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                    .FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);

                if (match == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Trận đấu không tồn tại." };

                var category = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == match.Tournament.CategoryId);

                // Số điện thoại 2 bên chỉ cho Ban tổ chức / Admin / chính 2 người thi đấu
                var ownerId = match.Tournament.OrganizerId;
                bool seePhones = isAdmin || (currentUserId.HasValue && (currentUserId.Value == ownerId
                    || match.Participant1?.UserId == currentUserId.Value || match.Participant2?.UserId == currentUserId.Value));

                var p1Name = mParticipantDisplayName(match.Participant1);
                var p2Name = mParticipantDisplayName(match.Participant2);
                var winnerName = mParticipantDisplayName(match.Winner);
                var presence = (await TournamentMatchTickets.PresenceAsync(_context, new[] { new TournamentMatchTickets.MatchSides(match.Id,
                    match.Participant1Id, match.Participant1?.TeamId, match.Participant2Id, match.Participant2?.TeamId,
                    SportFormatRules.MinPresent(match.Tournament.SportFormatJson)) })).GetValueOrDefault(match.Id);

                var detail = new MatchDetailResponse
                {
                    Id = match.Id,
                    TournamentId = match.TournamentId,
                    TournamentName = match.Tournament.Name,
                    SportName = category?.Name,
                    Scoring = category == null ? null : SportScoringRules.Limits(SportFormatRules.ForTournament(match.Tournament.SportFormatJson, category.ScoringRule, category.Name)),
                    MatchIndex = match.MatchIndex,
                    RoundName = match.RoundName,
                    Status = match.Status,
                    ScoredByReferee = match.ScoredByReferee,
                    CourtSlotId = match.CourtSlotId,
                    StartTime = match.EffectiveStart,
                    EndTime = match.EffectiveEnd,
                    CourtId = match.CourtSlot?.CourtId,
                    CourtName = match.CourtSlot?.Court?.Name,
                    FacilityName = match.CourtSlot?.Court?.Facility?.Name,
                    LiveState = LiveState(match), CalledAt = match.CalledAt, StartedAt = match.StartedAt, PlannedStartTime = match.PlannedStartTime,
                    Participant1Id = match.Participant1Id,
                    Participant1Name = p1Name,
                    Participant1Avatar = match.Participant1?.User?.AvatarUrl,
                    Participant1Phone = seePhones ? match.Participant1?.User?.Phone : null,
                    Participant2Id = match.Participant2Id,
                    Participant2Name = p2Name,
                    Participant2Avatar = match.Participant2?.User?.AvatarUrl,
                    Participant2Phone = seePhones ? match.Participant2?.User?.Phone : null,
                    Participant1CheckedIn = presence.P1,
                    Participant2CheckedIn = presence.P2,
                    WinnerId = match.WinnerId,
                    WinnerName = winnerName,
                    Scores = match.Scores.OrderBy(s => s.SetNumber).Select(s => new MatchSetScoreResponse
                    {
                        SetNumber = s.SetNumber,
                        ScoreP1 = s.ScoreP1,
                        ScoreP2 = s.ScoreP2,
                        IsTiebreak = s.SetNumber == SportScoringRules.TiebreakSetNumber
                    }).ToList(),
                    Officials = (await LoadOfficialsAsync(_context, new List<Guid> { match.Id })).GetValueOrDefault(match.Id) ?? new(),
                    CanScore = isAdmin || (currentUserId.HasValue && await CanScoreAsync(match, currentUserId.Value)),
                    Prediction = (await SportRatingHelper.PredictAsync(_context, new[] { match }, match.Tournament.CategoryId)).GetValueOrDefault(match.Id)
                };
                await FillScoreReportsAsync(detail, match, currentUserId);

                return new ApiResponse<object?> { StatusCode = 200, Message = "Success", Data = detail };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetMatchDetailAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        /// <summary>Lịch thi đấu của tôi (cá nhân hoặc đội tôi là thành viên), sắp theo giờ; trận chưa xếp giờ nằm cuối</summary>
        public async Task<ApiResponse<object?>> GetMyMatchesAsync(Guid userId, DateTime? from, DateTime? to)
        {
            var myTeamIds = await _context.TeamMembers.Where(tm => tm.AccountId == userId && !tm.IsDeleted).Select(tm => tm.TeamId)
                .Union(_context.Teams.Where(t => t.CreatedById == userId && !t.IsDeleted).Select(t => t.Id)).ToListAsync();

            var query = _context.BracketMatches.AsNoTracking()
                .Where(m => !m.IsDeleted && !m.Tournament.IsDeleted && m.Tournament.Status != TournamentStatus.CANCELLED)
                .Where(m => (m.Participant1 != null && !m.Participant1.IsDeleted && (m.Participant1.UserId == userId || (m.Participant1.TeamId != null && myTeamIds.Contains(m.Participant1.TeamId.Value))))
                         || (m.Participant2 != null && !m.Participant2.IsDeleted && (m.Participant2.UserId == userId || (m.Participant2.TeamId != null && myTeamIds.Contains(m.Participant2.TeamId.Value)))));
            if (from.HasValue)
            {
                var f = VietnamTime.StartOfDayUtc(from.Value);
                query = query.Where(m => m.CourtSlot == null || (m.StartTime ?? m.CourtSlot.StartTime) >= f);
            }
            if (to.HasValue)
            {
                var t = VietnamTime.StartOfDayUtc(to.Value.Date.AddDays(1));
                query = query.Where(m => m.CourtSlot == null || (m.StartTime ?? m.CourtSlot.StartTime) < t);
            }

            var rows = await query
                .Include(m => m.Tournament).ThenInclude(t => t.Facility)
                .Include(m => m.CourtSlot).ThenInclude(s => s!.Court).ThenInclude(c => c.Facility)
                .Include(m => m.Participant1).ThenInclude(p => p!.User)
                .Include(m => m.Participant1).ThenInclude(p => p!.Team)
                .Include(m => m.Participant2).ThenInclude(p => p!.User)
                .Include(m => m.Participant2).ThenInclude(p => p!.Team)
                .Include(m => m.Winner).ThenInclude(p => p!.User)
                .Include(m => m.Winner).ThenInclude(p => p!.Team)
                .Take(500).ToListAsync();

            bool Mine(TournamentParticipant? p) => p != null && (p.UserId == userId || (p.TeamId.HasValue && myTeamIds.Contains(p.TeamId.Value)));
            // Mã QR điểm danh từng trận trên vé của chính tôi (thành viên đội mỗi người 1 vé)
            var rowTourIds = rows.Select(m => m.TournamentId).Distinct().ToList();
            var myTickets = await _context.TournamentParticipants.AsNoTracking()
                .Where(p => p.UserId == userId && !p.IsDeleted && rowTourIds.Contains(p.TournamentId))
                .Select(p => new TournamentMatchTickets.TicketOwner(p.Id, p.TournamentId, p.TeamId, p.QrCode, p.PaymentStatus, p.Tournament.Status))
                .ToListAsync();
            var myMatchTickets = (await TournamentMatchTickets.LoadAsync(_context, myTickets, BookingService.QrSigningKey(_configuration)))
                .SelectMany(x => x.Value).GroupBy(x => x.MatchId).ToDictionary(g => g.Key, g => g.First());
            var data = rows
                .OrderBy(m => m.CourtSlot == null).ThenBy(m => m.EffectiveStart).ThenBy(m => m.Tournament.StartDate)
                .Select(m =>
                {
                    bool p1Mine = Mine(m.Participant1);
                    return new MyMatchResponse
                    {
                        MatchId = m.Id,
                        TournamentId = m.TournamentId,
                        TournamentName = m.Tournament.Name,
                        RoundName = m.RoundName,
                        Status = m.Status,
                        StartTime = m.EffectiveStart,
                        EndTime = m.EffectiveEnd,
                        CourtName = m.CourtSlot?.Court?.Name,
                        LiveState = LiveState(m), CalledAt = m.CalledAt,
                        // Giải nhiều cơ sở: trận đá ở cơ sở của sân được xếp
                        FacilityId = m.CourtSlot?.Court.FacilityId ?? m.Tournament.FacilityId,
                        FacilityName = (m.CourtSlot?.Court.Facility ?? m.Tournament.Facility)?.Name,
                        FacilityAddress = (m.CourtSlot?.Court.Facility ?? m.Tournament.Facility)?.StreetAddress,
                        MySideName = mParticipantDisplayName(p1Mine ? m.Participant1 : m.Participant2),
                        OpponentName = mParticipantDisplayName(p1Mine ? m.Participant2 : m.Participant1),
                        WinnerName = mParticipantDisplayName(m.Winner),
                        QrCode = myMatchTickets.GetValueOrDefault(m.Id)?.QrCode,
                        IsCheckedIn = myMatchTickets.GetValueOrDefault(m.Id)?.IsCheckedIn ?? false
                    };
                }).ToList();
            // Trận đã tới giờ mà chưa có kết quả, hoặc đang chờ xác nhận tỉ số: tôi có được gửi / trả lời tỉ số không
            var now = DateTimeOffset.UtcNow;
            var unscored = rows.Where(m => m.Tournament.Status == TournamentStatus.IN_PROGRESS && m.Status != "FINISHED" && m.Participant1Id != null && m.Participant2Id != null
                && (m.Status == MatchStatuses.PendingConfirm || m.EffectiveStart <= now)).ToList();
            var unscoredIds = unscored.Select(m => m.Id).ToList();
            var openReports = (await _context.MatchScoreSubmissions.AsNoTracking()
                .Where(s => unscoredIds.Contains(s.BracketMatchId) && OpenScoreReportStatuses.Contains(s.Status)).ToListAsync()).ToLookup(s => s.BracketMatchId);
            foreach (var m in unscored)
            {
                var item = data.First(d => d.MatchId == m.Id);
                (item.CanReportScore, item.CanRespondScore) = await ScoreRightsAsync(m, openReports[m.Id], userId);
            }
            // Trận liền trước trong ngày ở cơ sở khác: nhắc quãng đường và giờ nên xuất phát
            var timed = data.Where(m => m.CourtName != null).ToList();
            var travel = await TravelTimes.LoadAsync(_context, timed.Select(m => m.FacilityId));
            foreach (var (previous, next) in timed.Zip(timed.Skip(1)))
            {
                if (next.Status == "FINISHED" || next.FacilityId == previous.FacilityId || VietnamTime.ToVietnam(previous.StartTime!.Value).Date != VietnamTime.ToVietnam(next.StartTime!.Value).Date
                    || travel.RoadKm(previous.FacilityId, next.FacilityId) is not double km) continue;
                var duration = travel.Between(previous.FacilityId, next.FacilityId);
                next.Travel = new MatchTravelResponse
                {
                    FromMatchId = previous.MatchId, FromFacilityName = previous.FacilityName, DistanceKm = Math.Round(km, 1), TravelMinutes = (int)duration.TotalMinutes,
                    DepartBy = next.StartTime.Value.AddMinutes(-TournamentRules.CallLeadMinutes) - duration
                };
            }
            return new ApiResponse<object?> { StatusCode = 200, Message = data.Count == 0 ? "Bạn chưa có trận đấu nào" : "Success", Data = data };
        }

        /// <summary>Tìm giải công khai theo tên, có phân trang và sắp xếp theo ngày thi đấu / hạn đăng ký</summary>
        public async Task<ApiResponse<object?>> SearchTournamentsAsync(TournamentSearchRequest request)
        {
            request ??= new TournamentSearchRequest();
            int page = request.Page < 1 ? 1 : request.Page;
            int pageSize = request.PageSize < 1 ? 10 : Math.Min(request.PageSize, 50);
            var sort = (request.SortBy ?? "newest").Trim().ToLowerInvariant();
            if (sort is not ("newest" or "upcoming" or "deadline"))
                return new ApiResponse<object?> { StatusCode = 400, Message = "sortBy chỉ nhận: upcoming, deadline, newest" };

            var now = DateTimeOffset.UtcNow;
            var query = _context.Tournaments.AsNoTracking().Where(t => !t.IsDeleted && !t.IsLocked && t.ApprovalStatus == TournamentApprovalStatuses.Approved && t.Purpose != TournamentPurposes.Internal);
            if (!string.IsNullOrWhiteSpace(request.Keyword))
            {
                var pattern = $"%{request.Keyword.Trim()}%";
                query = query.Where(t => EF.Functions.ILike(t.Name, pattern));
            }
            if (request.FacilityId.HasValue) query = query.Where(t => t.FacilityId == request.FacilityId.Value);
            if (request.CategoryId.HasValue) query = query.Where(t => t.CategoryId == request.CategoryId.Value);
            if (!string.IsNullOrEmpty(request.Status))
            {
                if (!Enum.TryParse<TournamentStatus>(request.Status, true, out var st))
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"status chỉ nhận: {string.Join(", ", Enum.GetNames<TournamentStatus>())}" };
                query = query.Where(t => t.Status == st);
            }
            if (request.RegistrationOpen == true)
                query = query.Where(t => t.Status == TournamentStatus.OPEN
                    && (t.RegistrationDeadline != null ? t.RegistrationDeadline >= now : (t.StartDate == null || t.StartDate > now))
                    // Chưa đủ suất (giải đội tính theo số đội)
                    && (t.MaxParticipants <= 0 || _context.TournamentParticipants.Where(p => p.TournamentId == t.Id && !p.IsDeleted)
                        .Select(p => t.CategoryType == TournamentCategoryType.PREMADE_TEAMS ? (p.TeamId ?? p.Id) : p.Id).Distinct().Count() < t.MaxParticipants));

            var promotedIds = PromotionService.ActiveTargetIds(_context, PromotionService.Tournament);
            var promotedFirst = query.OrderByDescending(t => promotedIds.Contains(t.Id));
            IOrderedQueryable<Tournament> ordered = sort switch
            {
                // Sắp diễn ra: giải chưa bắt đầu theo ngày gần nhất, giải đã qua / chưa khai báo ngày xuống cuối
                "upcoming" => promotedFirst.ThenBy(t => t.StartDate == null || t.StartDate < now).ThenBy(t => t.StartDate),
                "deadline" => promotedFirst.ThenBy(t => t.RegistrationDeadline == null || t.RegistrationDeadline < now).ThenBy(t => t.RegistrationDeadline),
                _ => promotedFirst.ThenByDescending(t => t.CreatedAt)
            };

            int total = await query.CountAsync();
            var tours = await ordered.ThenBy(t => t.Id).Skip((page - 1) * pageSize).Take(pageSize)
                .Include(t => t.Facility).ToListAsync();
            var categoryIds = tours.Select(p => p.CategoryId).Distinct().ToList();
            var categories = await _context.SportCategories.Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name);
            var promotedSet = (await promotedIds.ToListAsync()).ToHashSet();

            var regCounts = await RegisteredCountsAsync(tours);
            var items = tours.Select(t => new TournamentListResponse
            {
                Id = t.Id,
                Name = t.Name,
                Status = t.Status.ToString(),
                Format = t.Format,
                Tier = t.Tier, Purpose = t.Purpose, MinRating = t.MinRating, MaxRating = t.MaxRating, MinRatedMatches = t.MinRatedMatches,
                FacilityId = t.FacilityId,
                FacilityName = t.Facility?.Name,
                FacilityAddress = t.Facility?.StreetAddress,
                CategoryId = t.CategoryId,
                CategoryName = categories.GetValueOrDefault(t.CategoryId),
                IsPromoted = promotedSet.Contains(t.Id),
                StartDate = t.StartDate,
                EndDate = t.EndDate,
                RegistrationDeadline = t.RegistrationDeadline,
                IsFull = IsFull(t, regCounts.GetValueOrDefault(t.Id)),
                IsRegistrationOpen = IsRegistrationOpen(t, now) && !IsFull(t, regCounts.GetValueOrDefault(t.Id)),
                ImageUrl = t.ImageUrl
            }).ToList();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Không tìm thấy giải đấu phù hợp" : "Success",
                Data = new PagedResponse<TournamentListResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        private static string? mParticipantDisplayName(TournamentParticipant? p)
        {
            if (p == null) return null;
            if (p.Team != null) return p.Team.Name;
            return p.User?.FullName;
        }

        public Task<ApiResponse<object?>> UpdateScoreAndAdvanceAsync(Guid ownerId, Guid matchId, UpdateMatchScoreRequest request, bool isAdmin = false)
            => ScoreMatchAsync(ownerId, matchId, request, isAdmin, viaComplaint: false);

        /// <summary>
        /// viaComplaint: sửa tỉ số khi xử lý khiếu nại kết quả trận (được sửa cả tỉ số trọng tài đã nhập).
        /// selfReport: chốt tỉ số 2 bên tự báo (tỉ số đó phải còn chờ xác nhận khi đã khóa giải)
        /// </summary>
        private async Task<ApiResponse<object?>> ScoreMatchAsync(Guid ownerId, Guid matchId, UpdateMatchScoreRequest request, bool isAdmin, bool viaComplaint, SelfReportClose? selfReport = null)
        {
            var match = await _context.BracketMatches
                .Include(m => m.Tournament).ThenInclude(t => t.Facility)
                .Include(m => m.Participant1!).ThenInclude(p => p.User!)
                .Include(m => m.Participant1!).ThenInclude(p => p.Team!)
                .Include(m => m.Participant2!).ThenInclude(p => p.User!)
                .Include(m => m.Participant2!).ThenInclude(p => p.Team!)
                .FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);

            if (match == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Trận đấu không tồn tại." };

            // Phân quyền: Ban tổ chức, hoặc trọng tài có tài khoản của giải (tới khi giải kết thúc)
            if (!isAdmin && !await CanScoreAsync(match, ownerId))
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền cập nhật điểm cho trận đấu của giải cơ sở này. Chỉ Ban tổ chức, Quản trị viên và trọng tài được phân công trận này mới được ghi điểm." };
            if (match.Tournament.Status == TournamentStatus.CANCELLED)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu đã bị hủy." };
            if (!isAdmin && match.Tournament.IsLocked)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Giải đấu đang bị Quản trị viên tạm khóa." };
            // Trọng tài đã nhập tỉ số: Ban tổ chức và trọng tài không cập nhật / sửa được nữa; sai thì đấu thủ gửi khiếu nại kết quả
            if (match.Status == "FINISHED" && match.ScoredByReferee && !isAdmin && !viaComplaint)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Tỉ số trận này do trọng tài nhập nên không thể cập nhật hay sửa. Nếu kết quả sai, đấu thủ gửi khiếu nại kết quả trận để Ban tổ chức / Quản trị viên xử lý." };
            bool byReferee = !isAdmin && match.Tournament.OrganizerId != ownerId;

            // Kiểm tra hai đấu thủ đã sẵn sàng thi đấu chưa
            if (!match.Participant1Id.HasValue || !match.Participant2Id.HasValue)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Trận đấu chưa sẵn sàng để nhập điểm vì chưa xác định đủ 2 đấu thủ từ vòng trước." };

            // Kiểm tra trạng thái trận đấu
            var editError = await FinishedEditErrorAsync(match);
            if (editError != null) return Res(400, editError);

            var (checkedScore, scoreError) = await CheckScoreAsync(match, request);
            if (checkedScore == null) return scoreError!;
            var (sets, resultType, isDraw, actualWinnerId, outcome, rules) = checkedScore;
            bool hasTiebreak = request.TiebreakP1.HasValue && request.TiebreakP2.HasValue;
            var seenFinishedAt = match.FinishedAt;
            var seenSides = (match.Participant1Id, match.Participant2Id);

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Khóa dòng bảng đấu rồi đọc lại: nhập điểm không chen giữa lúc hủy giải / nhập điểm chung kết khác
                // (tránh trả thưởng, quyết toán 2 lần hoặc ghi đè CANCELLED thành FINISHED)
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = {match.TournamentId} FOR UPDATE");
                await _context.Entry(match.Tournament).ReloadAsync();
                if (match.Tournament.Status is TournamentStatus.CANCELLED or TournamentStatus.FINISHED)
                {
                    await tx.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = match.Tournament.Status == TournamentStatus.CANCELLED ? "Giải đấu đã bị hủy." : "Giải đấu đã kết thúc, không thể cập nhật điểm." };
                }
                // Đọc lại trận: người khác vừa nhập tỉ số trong lúc chờ khóa thì không ghi đè lên kết quả đó
                await _context.Entry(match).ReloadAsync();
                if (match.FinishedAt?.ToUnixTimeMilliseconds() != seenFinishedAt?.ToUnixTimeMilliseconds() || (match.Participant1Id, match.Participant2Id) != seenSides)
                {
                    await tx.RollbackAsync();
                    return Res(409, "Trận đấu vừa được người khác cập nhật kết quả. Vui lòng tải lại trước khi nhập tỉ số.");
                }
                editError = await FinishedEditErrorAsync(match);
                if (editError != null)
                {
                    await tx.RollbackAsync();
                    return Res(400, editError);
                }
                if (!await CloseScoreReportsAsync(matchId, selfReport))
                {
                    await tx.RollbackAsync();
                    return Res(409, "Tỉ số này không còn chờ xác nhận (đối thủ đã gửi lại hoặc đã có phản đối). Vui lòng tải lại trận đấu.");
                }

                bool firstResult = match.Status != "FINISHED";
                match.WinnerId = actualWinnerId;
                match.Status = "FINISHED";
                match.ResultType = isDraw ? MatchResultTypes.Draw : resultType;
                match.FinishedAt = DateTimeOffset.UtcNow;
                if (byReferee) match.ScoredByReferee = true;
                // Elo tính sau khi hết hạn khiếu nại kết quả (job ProcessPendingRatingsAsync); sửa tỉ số thì hoàn lại lần tính cũ và chờ lại
                await SportRatingHelper.RevertMatchAsync(_context, match.Id);
                match.RatingAppliedAt = null;

                // Xóa chi tiết điểm cũ nếu đã từng nhập
                var existingScores = await _context.MatchScoreDetails.Where(s => s.BracketMatchId == matchId).ToListAsync();
                if (existingScores.Any())
                {
                    _context.MatchScoreDetails.RemoveRange(existingScores);
                }

                // Lưu chi tiết điểm từng hiệp
                foreach (var s in sets)
                {
                    _context.MatchScoreDetails.Add(new MatchScoreDetail
                    {
                        Id = Guid.NewGuid(),
                        BracketMatchId = matchId,
                        SetNumber = s.SetNumber,
                        ScoreP1 = s.ScoreP1,
                        ScoreP2 = s.ScoreP2
                    });
                }
                // Loạt sút luân lưu (bóng đá) lưu thành 1 dòng riêng với SetNumber = 99
                if (hasTiebreak)
                    _context.MatchScoreDetails.Add(new MatchScoreDetail
                    {
                        Id = Guid.NewGuid(), BracketMatchId = matchId, SetNumber = SportScoringRules.TiebreakSetNumber,
                        ScoreP1 = request.TiebreakP1!.Value, ScoreP2 = request.TiebreakP2!.Value
                    });

                // Vòng bảng: không đẩy ai lên; hết vòng bảng thì kết thúc giải (vòng tròn) hoặc sinh vòng loại trực tiếp
                bool isGroupMatch = match.Stage == BracketStages.Group;
                bool tournamentFinished = !isGroupMatch && match.MatchIndex == 1;
                string? championName = null;
                if (isGroupMatch)
                {
                    await _context.SaveChangesAsync();
                    (tournamentFinished, championName) = await OnGroupMatchFinishedAsync(match);
                }
                // Tiến đội thắng lên vòng tiếp theo trong cây nhị phân (Binary Tree Bracket)
                else if (match.MatchIndex > 1)
                {
                    int nextMatchIndex = match.MatchIndex / 2; // Floor division
                    var nextMatch = await _bracketRepo.GetMatchByIndexAsync(match.TournamentId, nextMatchIndex);
                    if (nextMatch != null)
                    {
                        if (match.MatchIndex % 2 == 0) nextMatch.Participant1Id = actualWinnerId;
                        else nextMatch.Participant2Id = actualWinnerId;

                        if (nextMatch.Participant1Id.HasValue && nextMatch.Participant2Id.HasValue)
                        {
                            nextMatch.Status = "SCHEDULED";
                        }
                        _context.BracketMatches.Update(nextMatch);
                    }
                }
                else
                {
                    // MatchIndex == 1 (Trận Chung kết - Final) -> đóng giải.
                    // Giải mới không giữ quỹ thưởng (BTC trao thưởng ngoài hệ thống); chỉ giải tạo trước thay đổi này
                    // còn quỹ đã giữ trong ví mới được trả thưởng tự động như cũ
                    bool hasHeldPrizeFund = await _context.Tournaments.AnyAsync(t => t.Id == match.TournamentId && t.PrizeFundAmount > 0);
                    var prizes = hasHeldPrizeFund
                        ? await _context.TournamentPrizes.Where(p => p.TournamentId == match.TournamentId && !p.IsDeleted).ToListAsync()
                        : new List<TournamentPrize>();

                    // Trao giải Nhất (1st)
                    var firstPrize = prizes.FirstOrDefault(p => p.Position == "1st" || p.Position == "1" || p.Position.ToLower().Contains("nhất"));
                    if (firstPrize != null && firstPrize.RewardAmount > 0)
                    {
                        var winner = await _context.TournamentParticipants.FirstOrDefaultAsync(p => p.Id == actualWinnerId && !p.IsDeleted);
                        if (winner != null)
                        {
                            await DistributePrizePayoutAsync(match.TournamentId, winner, firstPrize.RewardAmount, "PRIZE_1ST");
                        }
                    }

                    // Trao giải Nhì (2nd) - Dành cho đấu thủ về nhì trận Chung kết
                    var secondPrize = prizes.FirstOrDefault(p => p.Position == "2nd" || p.Position == "2" || p.Position.ToLower().Contains("nhì"));
                    if (secondPrize != null && secondPrize.RewardAmount > 0)
                    {
                        Guid runnerUpId = (actualWinnerId == match.Participant1Id) ? match.Participant2Id!.Value : match.Participant1Id!.Value;
                        var runnerUp = await _context.TournamentParticipants.FirstOrDefaultAsync(p => p.Id == runnerUpId && !p.IsDeleted);
                        if (runnerUp != null)
                        {
                            await DistributePrizePayoutAsync(match.TournamentId, runnerUp, secondPrize.RewardAmount, "PRIZE_2ND");
                        }
                    }

                    // Đóng giải đấu: Chuyển Tournament.Status = FINISHED
                    var tour = await _context.Tournaments.FirstOrDefaultAsync(t => t.Id == match.TournamentId && !t.IsDeleted);
                    if (tour != null)
                    {
                        tour.Status = TournamentStatus.FINISHED;
                        _context.Tournaments.Update(tour);
                    }
                }

                // Check-out vé giải: lượt điểm danh của trận này; đấu thủ thua bị loại sau trận này; trận chung kết thì check-out mọi người còn lại
                await CheckInService.CheckOutMatchAsync(_context, match.Id, DateTimeOffset.UtcNow);
                Guid eliminatedId = actualWinnerId == match.Participant1Id ? match.Participant2Id!.Value : match.Participant1Id!.Value;
                if (tournamentFinished || !isGroupMatch)
                    await CheckInService.CheckOutTournamentAsync(_context, match.TournamentId, tournamentFinished ? null : eliminatedId, actualWinnerId, DateTimeOffset.UtcNow);
                var redCards = firstResult ? await PenalizeRedCardsAsync(match) : new();

                await _context.SaveChangesAsync();

                if (tournamentFinished)
                {
                    await SettleTournamentMoneyAsync(match.TournamentId);
                    await _context.SaveChangesAsync();
                }

                // Trả lại các ca sân chưa tới giờ đang giữ cho trận vừa xong (đấu sớm),
                // hoặc cho mọi trận của giải nếu đây là trận chung kết (giải đã kết thúc)
                // Giải kết thúc sớm: Ban tổ chức (không phải chủ sân) đã chốt thuê thì không trả lại các ca thuê chưa đá - ca vẫn giữ cho giải,
                // tiền thuê về chủ sân khi tới giờ như bình thường. Giải chủ sân tự tổ chức: các ca chưa đá mở lại cho khách đặt
                if (tournamentFinished) await ReleaseTournamentCourtTimeAsync(match.TournamentId, finishedEarly: true);
                else await ReleaseFutureReservedSlotsAsync(_context.BracketMatches.Where(m => m.Id == matchId));
                await tx.CommitAsync();
                if (firstResult) await OnCourtFreedAsync(match);

                {
                    var name1 = mParticipantDisplayName(match.Participant1) ?? "Đấu thủ 1";
                    var name2 = mParticipantDisplayName(match.Participant2) ?? "Đấu thủ 2";
                    var winnerName = actualWinnerId == match.Participant1Id ? name1 : name2;
                    string score = $"{name1} {outcome.Summary} {name2}";
                    if (actualWinnerId == null)
                        await NotifyTournamentAsync(await GetParticipantUserIdsAsync(new[] { match.Participant1Id!.Value, match.Participant2Id!.Value }), "Kết quả trận đấu",
                            $"Kết quả {match.RoundName}: {score}. Hai bên hòa.", match.TournamentId, match.Id);
                    else
                    {
                        var loserId = actualWinnerId == match.Participant1Id ? match.Participant2Id!.Value : match.Participant1Id!.Value;
                        await NotifyTournamentAsync(await GetParticipantUserIdsAsync(new[] { actualWinnerId.Value }), "Bạn đã thắng trận",
                            $"Kết quả {match.RoundName}: {score}. Chúc mừng {winnerName}!", match.TournamentId, match.Id);
                        await NotifyTournamentAsync(await GetParticipantUserIdsAsync(new[] { loserId }), "Kết quả trận đấu",
                            $"Kết quả {match.RoundName}: {score}. {winnerName} thắng trận này.", match.TournamentId, match.Id);
                    }

                    foreach (var (userId, points) in redCards)
                        await NotifyTournamentAsync(new[] { userId }, "Bạn bị trừ điểm Fair Play", $"Bạn bị trừ {points:0.##} điểm Fair Play vì thẻ đỏ ở trận {match.RoundName}."
                            + (match.Participant1!.TeamId == null ? "" : " Nếu đội còn trận trong giải, bạn phải nghỉ trận kế tiếp."), match.TournamentId, match.Id);

                    if (tournamentFinished)
                    {
                        // Chung kết xong: báo toàn bộ người tham gia giải
                        var allParticipantIds = await _context.TournamentParticipants.AsNoTracking()
                            .Where(p => p.TournamentId == match.TournamentId && !p.IsDeleted)
                            .Select(p => p.Id)
                            .ToListAsync();
                        await NotifyTournamentAsync(await GetParticipantUserIdsAsync(allParticipantIds), "Giải đấu đã kết thúc",
                            $"Giải đấu đã kết thúc. Nhà vô địch: {championName ?? winnerName}.", match.TournamentId);
                    }
                }

                var p1Str = mParticipantDisplayName(match.Participant1) ?? "Đấu thủ 1";
                var p2Str = mParticipantDisplayName(match.Participant2) ?? "Đấu thủ 2";
                var winnerStr = actualWinnerId == null ? null : (actualWinnerId == match.Participant1Id) ? p1Str : p2Str;

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = actualWinnerId == null
                        ? $"Cập nhật tỉ số thành công. Hai bên hòa {outcome.Summary}."
                        : $"Cập nhật tỉ số thành công. '{winnerStr}' chiến thắng với tỉ số {outcome.Summary}.",
                    Data = new
                    {
                        matchId = match.Id,
                        roundName = match.RoundName,
                        status = "FINISHED",
                        resultType = match.ResultType,
                        winnerId = actualWinnerId,
                        winnerName = winnerStr,
                        scoreSummary = $"{p1Str} {outcome.Summary} {p2Str}",
                        scoringMode = rules.Mode == SportScoringRules.ScoringMode.Sets ? "SETS" : "TOTAL_SCORE",
                        scoreP1 = outcome.ScoreP1,
                        scoreP2 = outcome.ScoreP2,
                        sets = sets.Select(s => new { s.SetNumber, s.ScoreP1, s.ScoreP2 }),
                        tiebreak = hasTiebreak ? new { scoreP1 = request.TiebreakP1, scoreP2 = request.TiebreakP2 } : null,
                        isTournamentFinished = tournamentFinished
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "UpdateScoreAndAdvanceAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        /// <summary>Lý do không sửa được kết quả trận đã xong (vòng sau đã đá, giải / vòng bảng đã kết thúc); null = nhập / sửa được</summary>
        private async Task<string?> FinishedEditErrorAsync(BracketMatch match)
        {
            if (match.Status != "FINISHED") return null;
            if (match.Stage == BracketStages.Group)
                return match.Tournament.Status == TournamentStatus.FINISHED
                    || await _context.BracketMatches.AnyAsync(m => m.TournamentId == match.TournamentId && m.Stage == BracketStages.Knockout && !m.IsDeleted)
                    ? "Vòng bảng đã kết thúc, không thể sửa tỉ số." : null;
            if (match.MatchIndex <= 1) return "Trận Chung kết đã kết thúc và giải đấu đã trao thưởng hoàn tất.";
            int nextIndex = match.MatchIndex / 2;
            return await _context.BracketMatches.AnyAsync(m => m.TournamentId == match.TournamentId && m.MatchIndex == nextIndex
                    && (m.Status == "FINISHED" || m.Status == MatchStatuses.PendingConfirm || m.StartedAt != null))
                ? "Không thể chỉnh sửa điểm vì vòng đấu tiếp theo đã diễn ra." : null;
        }

        /// <summary>Tỉ số đã kiểm tra theo luật môn. WinnerId = null là hòa (IsDraw)</summary>
        private sealed record CheckedScore(List<MatchSetScoreDto> Sets, string ResultType, bool IsDraw, Guid? WinnerId, SportScoringRules.Result Outcome, SportScoringRules.Profile Rules);

        /// <summary>Kiểm tra tỉ số gửi lên theo luật môn / thể thức của giải và xác định bên thắng (trận đã đủ 2 đấu thủ; không ghi gì)</summary>
        private async Task<(CheckedScore? Score, ApiResponse<object?>? Error)> CheckScoreAsync(BracketMatch match, UpdateMatchScoreRequest request)
        {
            // Loại kết quả: không ra sân / bỏ cuộc giữa trận thì BTC chỉ định bên thắng
            var resultType = string.IsNullOrWhiteSpace(request.ResultType) ? MatchResultTypes.Normal : request.ResultType.Trim().ToUpperInvariant();
            if (resultType is not (MatchResultTypes.Normal or MatchResultTypes.Walkover or MatchResultTypes.Retired))
                return (null, Res(400, "Loại kết quả chỉ nhận: NORMAL, WALKOVER, RETIRED."));
            bool specialResult = resultType != MatchResultTypes.Normal;
            if (specialResult && request.WinnerId != match.Participant1Id && request.WinnerId != match.Participant2Id)
                return (null, Res(400, "Kết quả không ra sân / bỏ cuộc phải chỉ định đấu thủ thắng (WinnerId là 1 trong 2 bên của trận)."));

            // Chuẩn hóa danh sách điểm các hiệp (Hỗ trợ cả format sets[] lẫn scoreP1/scoreP2)
            var sets = request.Sets?.Where(s => s != null).ToList() ?? new List<MatchSetScoreDto>();
            if (resultType == MatchResultTypes.Walkover) sets.Clear();
            else if (!sets.Any())
            {
                if (request.ScoreP1.HasValue && request.ScoreP2.HasValue)
                {
                    sets.Add(new MatchSetScoreDto
                    {
                        SetNumber = 1,
                        ScoreP1 = request.ScoreP1.Value,
                        ScoreP2 = request.ScoreP2.Value
                    });
                }
                else
                {
                    return (null, Res(400, "Vui lòng nhập điểm số các hiệp đấu (Sets hoặc ScoreP1, ScoreP2)."));
                }
            }

            // Lấy thông tin môn thể thao để áp dụng luật tính điểm
            var category = await _context.SportCategories.FirstOrDefaultAsync(c => c.Id == match.Tournament.CategoryId);
            string? sportName = category?.Name;

            // Kiểm tra tỉ số theo luật từng môn và xác định bên thắng
            for (int i = 0; i < sets.Count; i++) sets[i].SetNumber = i + 1;
            var rules = SportFormatRules.ForTournament(match.Tournament.SportFormatJson, category?.ScoringRule, sportName);
            // Vòng bảng được hòa theo thể thức (bóng đá) - không cần luân lưu: điểm hòa theo thể thức, Elo tính hòa. Loại trực tiếp vẫn phải có bên thắng
            bool isDraw = !specialResult && match.Stage == BracketStages.Group && rules.AllowDrawInGroupStage
                && !request.TiebreakP1.HasValue && !request.TiebreakP2.HasValue && sets.Count > 0
                && sets.Sum(x => x.ScoreP1) == sets.Sum(x => x.ScoreP2);
            if (isDraw)
            {
                // Kiểm tra tỉ số các hiệp theo luật môn như trận có bên thắng
                var check = SportScoringRules.Evaluate(rules, sets.Select(x => (x.ScoreP1, x.ScoreP2)).ToList(), null, null, groupDraw: true);
                if (check.Error != null) return (null, Res(400, check.Error));
                if (request.WinnerId.HasValue) return (null, Res(400, "Tỉ số hòa nên trận không có đấu thủ thắng (bỏ WinnerId)."));
            }
            var outcome = isDraw
                ? new SportScoringRules.Result { WinnerSide = 0, ScoreP1 = sets.Sum(x => x.ScoreP1), ScoreP2 = sets.Sum(x => x.ScoreP2), Summary = $"{sets.Sum(x => x.ScoreP1)} - {sets.Sum(x => x.ScoreP2)} (hòa)" }
                : specialResult
                ? new SportScoringRules.Result
                {
                    WinnerSide = request.WinnerId == match.Participant1Id ? 1 : 2,
                    ScoreP1 = sets.Sum(x => x.ScoreP1), ScoreP2 = sets.Sum(x => x.ScoreP2),
                    Summary = resultType == MatchResultTypes.Walkover ? "thắng do đối thủ không ra sân" : "thắng do đối thủ bỏ cuộc"
                }
                : SportScoringRules.Evaluate(rules, sets.Select(x => (x.ScoreP1, x.ScoreP2)).ToList(), request.TiebreakP1, request.TiebreakP2);
            if (outcome.Error != null)
                return (null, Res(400, outcome.Error));
            Guid? actualWinnerId = isDraw ? null : outcome.WinnerSide == 1 ? match.Participant1Id!.Value : match.Participant2Id!.Value;

            // Nếu người dùng có gửi WinnerId lên, kiểm tra xem có khớp với kết quả điểm số không
            if (!isDraw && request.WinnerId.HasValue && request.WinnerId.Value != actualWinnerId)
            {
                var p1Name = mParticipantDisplayName(match.Participant1) ?? "Đấu thủ 1";
                var p2Name = mParticipantDisplayName(match.Participant2) ?? "Đấu thủ 2";
                var expectedWinner = (actualWinnerId == match.Participant1Id) ? p1Name : p2Name;
                return (null, Res(400, $"Đấu thủ thắng được chỉ định không hợp lệ. Theo tỉ số {outcome.Summary}, bên chiến thắng phải là '{expectedWinner}'."));
            }

            return (new CheckedScore(sets, resultType, isDraw, actualWinnerId, outcome, rules), null);
        }

        /// <summary>
        /// Bảng đấu đội: số thành viên (gồm đội trưởng) phải nằm trong giới hạn của bảng, bảng không đặt thì theo cấu hình môn
        /// </summary>
        private async Task<string?> TeamSizeErrorAsync(Tournament tour, Team team)
        {
            var sport = await _context.SportCategories.AsNoTracking()
                .Where(c => c.Id == tour.CategoryId).Select(c => new { c.Name, c.ScoringRule, c.SportType, c.MinTeamSize, c.MaxTeamSize }).FirstOrDefaultAsync();
            var (min, max) = SportTeamFormats.TournamentLimits(tour.MinTeamSize, tour.MaxTeamSize, sport?.MinTeamSize, sport?.MaxTeamSize, sport?.ScoringRule, sport?.Name, sport?.SportType);
            if (min == null && max == null) return null;

            var memberIds = await _context.TeamMembers.AsNoTracking()
                .Where(m => m.TeamId == team.Id && !m.IsDeleted).Select(m => m.AccountId).ToListAsync();
            int count = memberIds.Append(team.CreatedById).Distinct().Count();
            if (min.HasValue && count < min)
                return $"Đội '{team.Name}' mới có {count} thành viên, bảng đấu {sport?.Name} này yêu cầu tối thiểu {min} thành viên mỗi đội.";
            if (max.HasValue && count > max)
                return $"Đội '{team.Name}' có {count} thành viên, vượt quá tối đa {max} thành viên mỗi đội của bảng đấu này.";
            return null;
        }

        #region Hủy / xóa giải

        /// <summary>
        /// Hủy giải: hoàn toàn bộ lệ phí đang giữ cho người chơi,
        /// trả chủ sân phần quỹ thưởng chưa dùng, trả các ca sân chưa tới giờ, thông báo cho người tham gia.
        /// Tiền thưởng đã trả cho các trận đã xong được giữ nguyên
        /// </summary>
        public Task<ApiResponse<object?>> CancelTournamentAsync(Guid actorId, Guid tournamentId, string? reason, bool isAdmin = false, decimal? rentRefundPercent = null) =>
            CancelTournamentCoreAsync(actorId, tournamentId, reason, isAdmin, organizerFault: true, rentRefundPercent);

        /// <summary>Ban tổ chức hủy giải đã duyệt, đã có người đăng ký: bị trừ điểm và tính 1 lần vi phạm; từ 2 lần trong khoảng này bị cấm tạo giải</summary>
        internal static TimeSpan OrganizerCancelWindow => RuntimeSettings.Days(SettingKeys.TournamentOrganizerCancelWindowDays);
        internal static int OrganizerCancelBanThreshold => RuntimeSettings.Int(SettingKeys.TournamentOrganizerCancelBanThreshold);
        internal static TimeSpan OrganizerBanDuration => RuntimeSettings.Days(SettingKeys.TournamentOrganizerBanDays);
        /// <summary>Ban tổ chức không phải chủ sân hủy giải khi còn không quá khoảng này tới ngày bắt đầu: báo khẩn chủ sân + Admin</summary>
        internal static TimeSpan UrgentCancelWindow => RuntimeSettings.Days(SettingKeys.TournamentUrgentCancelDays);
        /// <summary>
        /// Sàn % hoàn tiền thuê ca chưa đá khi giải hủy vì thiếu người: hạn quyết định nằm trong 48h trước ngày bắt đầu nên theo mốc hủy
        /// đặt sân ca ngày đầu luôn hoàn 0%, trong khi ca được mở lại cho khách khác đặt
        /// </summary>
        internal static decimal ShortOfPlayersMinRentRefundPercent => RuntimeSettings.Get(SettingKeys.TournamentShortOfPlayersMinRentRefundPercent);

        /// <summary>
        /// organizerFault = false: hủy do hệ thống / do thiếu người khi hết hạn đăng ký, không tính vi phạm cho Ban tổ chức.
        /// bySystem = true: job tự hủy khi Ban tổ chức không quyết định kịp
        /// </summary>
        private async Task<ApiResponse<object?>> CancelTournamentCoreAsync(Guid actorId, Guid tournamentId, string? reason, bool isAdmin, bool organizerFault,
            decimal? rentRefundPercent = null, bool bySystem = false)
        {
            reason = reason?.Trim();
            if (rentRefundPercent is < 0 or > 100) return new ApiResponse<object?> { StatusCode = 400, Message = "Phần trăm hoàn tiền thuê sân phải từ 0 đến 100." };
            if (string.IsNullOrEmpty(reason)) return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng nhập lý do hủy giải." };
            if (reason.Length > 500) return new ApiResponse<object?> { StatusCode = 400, Message = "Lý do tối đa 500 ký tự." };

            var tour = await _context.Tournaments.Include(t => t.Facility).FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };
            if (tour.OrganizerId != actorId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền quản lý giải đấu này." };
            if (tour.Status == TournamentStatus.CANCELLED) return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu đã bị hủy trước đó." };
            if (tour.Status == TournamentStatus.FINISHED) return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu đã kết thúc, không thể hủy." };

            var targets = new List<Tournament> { tour };
            var targetIds = targets.Select(t => t.Id).ToList();
            var participantIds = await _context.TournamentParticipants.Where(p => targetIds.Contains(p.TournamentId) && !p.IsDeleted).Select(p => p.Id).ToListAsync();
            var userIds = await GetParticipantUserIdsAsync(participantIds);

            var now = DateTimeOffset.UtcNow;
            // Admin hủy hộ (vd lỗi phía cơ sở): tiền thuê ca chưa đá mặc định hoàn 100% cho Ban tổ chức; Ban tổ chức / hệ thống hủy: theo mốc hủy đặt sân
            bool adminCancel = isAdmin && actorId != tour.OrganizerId;
            decimal? rentPct = adminCancel ? (rentRefundPercent ?? 100m) : null;
            // Ban tổ chức tự hủy (không phải Admin hủy hộ, không phải hệ thống hủy do thiếu người)
            bool selfCancel = organizerFault && !isAdmin && actorId == tour.OrganizerId;
            bool hasRegistrations = await _context.TournamentParticipants.AnyAsync(p => targetIds.Contains(p.TournamentId) && !p.IsDeleted && p.PaymentStatus != PaymentStatus.REFUNDED);
            bool penalize = selfCancel && tour.ApprovalStatus == TournamentApprovalStatuses.Approved && hasRegistrations;
            bool urgent = selfCancel && tour.OrganizerId != tour.Facility.OwnerId && tour.StartDate.HasValue && tour.StartDate.Value - now <= UrgentCancelWindow;

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Khóa dòng giải rồi đọc lại: 2 lượt hủy cùng lúc, hoặc hủy giải trùng lúc người chơi rút đăng ký, không hoàn phí 2 lần
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = ANY({targetIds.ToArray()}) ORDER BY \"Id\" FOR UPDATE");
                foreach (var t in targets) await _context.Entry(t).ReloadAsync();
                if (targets.Any(t => t.IsDeleted))
                {
                    await tx.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };
                }
                if (tour.Status == TournamentStatus.CANCELLED || targets.Any(t => t.Status is TournamentStatus.CANCELLED or TournamentStatus.FINISHED || t.SettledAt != null))
                {
                    await tx.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = tour.Status == TournamentStatus.CANCELLED
                        ? "Giải đấu đã bị hủy trước đó." : "Trạng thái giải đấu vừa thay đổi, vui lòng tải lại và thử lại." };
                }

                decimal fairPlayPenalty = 0;
                int organizerCancelCount = 0;
                DateTimeOffset? bannedUntil = null;
                if (penalize)
                {
                    var organizer = await _context.Accounts.FirstAsync(a => a.Id == tour.OrganizerId);
                    organizer.OrganizerCancelCount++;
                    organizerCancelCount = organizer.OrganizerCancelCount;
                    tour.OrganizerCancelPenalizedAt = now;
                    fairPlayPenalty = await FairPlayRules.ApplyAsync(_context, organizer.Id, FairPlayRules.OrganizerCancelPenalty, FairPlayRules.SourceCancel,
                        $"Ban tổ chức tự hủy giải \"{tour.Name}\" đã có người đăng ký: {reason}", tour.Id);
                    int recent = 1 + await _context.Tournaments.CountAsync(t => t.OrganizerId == organizer.Id && t.Id != tour.Id
                        && t.OrganizerCancelPenalizedAt != null && t.OrganizerCancelPenalizedAt > now - OrganizerCancelWindow);
                    if (recent >= OrganizerCancelBanThreshold && !(organizer.TournamentBannedUntil > now))
                    {
                        organizer.TournamentBannedUntil = now + OrganizerBanDuration;
                        bannedUntil = organizer.TournamentBannedUntil;
                    }
                }

                decimal refunded = 0, prizeReturned = 0;
                decimal promotionRefunded = 0;
                foreach (var t in targets)
                {
                    var (r, p) = await ReturnTournamentMoneyAsync(t);
                    refunded += r; prizeReturned += p;
                    promotionRefunded += await PromotionService.EndAndRefundAsync(_context, _walletRepo, PromotionService.Tournament, t.Id);
                    t.Status = TournamentStatus.CANCELLED;
                    t.CancelledAt = DateTimeOffset.UtcNow;
                    t.CancelReason = reason;
                }
                await _context.TournamentParticipants
                    .Where(p => targetIds.Contains(p.TournamentId) && !p.IsDeleted && p.PaymentStatus == PaymentStatus.PAID)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.PaymentStatus, PaymentStatus.REFUNDED));
                foreach (var id in targetIds) await CheckInService.CheckOutTournamentAsync(_context, id, null, null, DateTimeOffset.UtcNow);
                await _context.SaveChangesAsync();
                int releasedSlots = 0;
                foreach (var id in targetIds) releasedSlots += await ReleaseTournamentCourtTimeAsync(id, rentPct, organizerFault ? 0m : ShortOfPlayersMinRentRefundPercent);
                await tx.CommitAsync();

                var by = bySystem ? "Hệ thống" : isAdmin && tour.OrganizerId != actorId ? "Quản trị viên" : "Ban tổ chức";
                var partnerOwners = await _context.TournamentFacilities.Where(f => f.TournamentId == tour.Id && !f.IsDeleted && f.Status == TournamentFacilityStatuses.Approved && f.Facility.OwnerId != tour.OrganizerId)
                    .Select(f => f.Facility.OwnerId).Distinct().ToListAsync();
                await NotifyTournamentAsync(partnerOwners, "Giải đấu thuê sân của bạn đã bị hủy",
                    $"{by} đã hủy giải \"{tour.Name}\", các ca chưa tới giờ tại cơ sở của bạn đã mở lại. Lý do: {reason}", tour.Id);
                await NotifyTournamentAsync(userIds, "Giải đấu đã bị hủy",
                    $"{by} đã hủy giải \"{tour.Name}\". Lệ phí đã được hoàn về ví của bạn. Lý do: {reason}", tour.Id);
                if (!organizerFault)
                {
                    // Hủy vì thiếu người: báo Ban tổ chức khi hệ thống tự hủy, báo chủ sân ca đã mở lại và tiền thuê nhận được
                    var rent = await _context.TournamentCourtRentals.AsNoTracking()
                        .Where(r => targetIds.Contains(r.TournamentId) && !r.IsDeleted && r.SettledAt >= now)
                        .Select(r => new { r.RefundedAmount, r.OwnerEarning }).ToListAsync();
                    decimal rentRefunded = rent.Sum(r => r.RefundedAmount), ownerEarning = rent.Sum(r => r.OwnerEarning);
                    if (bySystem)
                        await NotifyTournamentAsync(new[] { tour.OrganizerId }, "Giải đấu đã tự hủy do thiếu người",
                            $"Hệ thống đã hủy giải \"{tour.Name}\". Lý do: {reason} Lệ phí đã được hoàn cho người chơi"
                            + (rentRefunded > 0 ? $", {rentRefunded:N0} Điểm tiền thuê sân đã được hoàn về ví của bạn." : "."), tour.Id);
                    if (tour.Facility.OwnerId != tour.OrganizerId && (releasedSlots > 0 || ownerEarning > 0))
                        await NotifyTournamentAsync(new[] { tour.Facility.OwnerId }, "Giải đấu tại cơ sở của bạn đã hủy do thiếu người",
                            $"Giải \"{tour.Name}\" tại {tour.Facility.Name} đã hủy vì không đủ người đăng ký."
                            + (releasedSlots > 0 ? $" {releasedSlots} ca sân đã giữ cho giải được mở lại để nhận khách đặt." : "")
                            + (ownerEarning > 0 ? $" Bạn nhận {ownerEarning:N0} Điểm tiền thuê sân (đã trừ phí)." : ""), tour.Id);
                }
                if (isAdmin && tour.OrganizerId != actorId)
                    await NotifyTournamentAsync(new[] { tour.OrganizerId }, "Giải đấu của bạn đã bị hủy",
                        $"Quản trị viên đã hủy giải \"{tour.Name}\". Phần quỹ thưởng chưa dùng ({prizeReturned:N0} Điểm) đã được trả về ví. Lý do: {reason}", tour.Id);
                if (penalize)
                    await NotifyTournamentAsync(new[] { tour.OrganizerId }, bannedUntil.HasValue ? "Bị cấm tạo giải đấu" : "Bị trừ điểm Fair Play do hủy giải",
                        $"Bạn đã hủy giải \"{tour.Name}\" khi đã có người đăng ký" + (fairPlayPenalty != 0 ? $" nên bị trừ {Math.Abs(fairPlayPenalty):0.##} điểm Fair Play." : ".")
                        + (bannedUntil.HasValue
                            ? $" Bạn đã hủy từ {OrganizerCancelBanThreshold} giải trong {OrganizerCancelWindow.TotalDays:0} ngày nên bị cấm tạo giải mới đến {VietnamTime.Format(bannedUntil.Value)}."
                            : $" Điểm Fair Play dưới {FairPlayRules.MinOrganizerScore:0} sẽ không được tạo giải mới."), tour.Id);
                if (urgent)
                {
                    var adminIds = await _context.Accounts.AsNoTracking().Where(a => a.RoleId == RoleIds.Admin && a.IsActive && !a.IsDeleted).Select(a => a.Id).ToListAsync();
                    var organizerName = await _context.Accounts.AsNoTracking().Where(a => a.Id == tour.OrganizerId).Select(a => a.FullName).FirstOrDefaultAsync();
                    await NotifyTournamentAsync(adminIds.Append(tour.Facility.OwnerId), "[Khẩn] Ban tổ chức hủy giải sát ngày thi đấu",
                        $"Ban tổ chức {organizerName} đã hủy giải \"{tour.Name}\" tại {tour.Facility.Name}, chỉ còn {Math.Max(0, (tour.StartDate!.Value - now).TotalDays):0.#} ngày tới ngày bắt đầu "
                        + $"({VietnamTime.Format(tour.StartDate.Value)}). Đã giải phóng {releasedSlots} ca sân đã giữ cho giải. Lý do: {reason}", tour.Id);
                }

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = "Đã hủy giải đấu, hoàn lệ phí cho người tham gia và trả lại quỹ thưởng chưa dùng."
                        + (penalize && fairPlayPenalty != 0 ? $" Bạn bị trừ {Math.Abs(fairPlayPenalty):0.##} điểm Fair Play vì hủy giải đã có người đăng ký." : "")
                        + (bannedUntil.HasValue ? $" Bạn bị cấm tạo giải mới đến {VietnamTime.Format(bannedUntil.Value)}." : ""),
                    Data = new
                    {
                        cancelledTournaments = targetIds, refundedEntryFees = refunded, prizeFundReturned = prizeReturned, notifiedUsers = userIds.Count,
                        releasedCourtSlots = releasedSlots, promotionRefunded, fairPlayPenalty, organizerCancelCount = penalize ? organizerCancelCount : (int?)null,
                        tournamentBannedUntil = bannedUntil, urgentNotified = urgent
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "CancelTournamentAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        /// <summary>
        /// Xóa giải (xóa mềm): chỉ khi chưa có ai đăng ký còn hiệu lực hoặc giải đã bị hủy.
        /// Trả lại quỹ thưởng còn giữ và các ca sân đã giữ
        /// </summary>
        public async Task<ApiResponse<object?>> DeleteTournamentAsync(Guid actorId, Guid tournamentId, bool isAdmin = false)
        {
            var tour = await _context.Tournaments.Include(t => t.Facility).FirstOrDefaultAsync(t => t.Id == tournamentId && !t.IsDeleted);
            if (tour == null) return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };
            if (tour.OrganizerId != actorId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền quản lý giải đấu này." };

            var all = new List<Tournament> { tour };
            var ids = all.Select(t => t.Id).ToList();

            using var tx = await _context.Database.BeginTransactionAsync();
            // Khóa dòng giải rồi đọc lại trước khi kiểm tra: không chen giữa lúc người chơi đăng ký / sinh sơ đồ / hủy giải
            // (tránh xóa giải còn lệ phí đang giữ hoặc trả quỹ thưởng 2 lần). Return trước Commit = rollback
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Tournaments\" WHERE \"Id\" = ANY({ids.ToArray()}) ORDER BY \"Id\" FOR UPDATE");
            foreach (var t in all) await _context.Entry(t).ReloadAsync();
            if (all.Any(t => t.IsDeleted))
                return new ApiResponse<object?> { StatusCode = 404, Message = "Giải đấu không tồn tại." };
            if (all.Any(t => t.Status == TournamentStatus.IN_PROGRESS || t.Status == TournamentStatus.FINISHED))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đã diễn ra hoặc kết thúc, không thể xóa. Hãy dùng chức năng hủy giải." };
            var hasRegistrations = await _context.TournamentParticipants.AnyAsync(p => ids.Contains(p.TournamentId) && !p.IsDeleted
                && p.PaymentStatus != PaymentStatus.REFUNDED && p.Tournament.Status != TournamentStatus.CANCELLED);
            if (hasRegistrations)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đã có người đăng ký. Hãy hủy giải (hoàn lệ phí cho người chơi) trước khi xóa." };

            try
            {
                decimal prizeReturned = 0;
                foreach (var t in all)
                {
                    prizeReturned += (await ReturnTournamentMoneyAsync(t)).PrizeReturned;
                    await PromotionService.EndAndRefundAsync(_context, _walletRepo, PromotionService.Tournament, t.Id);
                    t.IsDeleted = true;
                }
                await _context.SaveChangesAsync();
                foreach (var id in ids) await ReleaseTournamentCourtTimeAsync(id);
                await tx.CommitAsync();
                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = prizeReturned > 0 ? $"Đã xóa giải đấu và trả {prizeReturned:N0} Điểm quỹ thưởng về ví." : "Đã xóa giải đấu.",
                    Data = new { deletedTournaments = ids, prizeFundReturned = prizeReturned }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "DeleteTournamentAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau." };
            }
        }

        /// <summary>
        /// Trả tiền của 1 bảng đấu chưa quyết toán: hoàn phí đang giữ cho người chơi và phần quỹ thưởng chưa dùng cho chủ sân
        /// </summary>
        private async Task<(decimal Refunded, decimal PrizeReturned)> ReturnTournamentMoneyAsync(Tournament tour)
        {
            if (tour.SettledAt != null) return (0, 0);
            var ownerId = await _context.Facilities.Where(f => f.Id == tour.FacilityId).Select(f => f.OwnerId).FirstAsync();

            var held = await _context.Transactions.AsNoTracking()
                .Where(t => t.ReferenceId == tour.Id && t.Status == "SUCCESS"
                    && (t.Type == TransactionType.FREEZE || t.Type == TransactionType.REFUND))
                .GroupBy(t => t.WalletId)
                .Select(g => new { WalletId = g.Key, Amount = g.Sum(t => t.Type == TransactionType.FREEZE ? t.Amount : -t.Amount) })
                .Where(x => x.Amount > 0)
                .ToListAsync();
            var payerUserIds = await _context.Wallets.AsNoTracking()
                .Where(w => held.Select(h => h.WalletId).Contains(w.Id))
                .ToDictionaryAsync(w => w.Id, w => w.UserId);
            var wallets = await _walletRepo.GetOrCreateWalletsForUpdateAsync(payerUserIds.Values.Append(ownerId));

            decimal refunded = 0;
            foreach (var h in held)
            {
                var w = wallets[payerUserIds[h.WalletId]];
                w.FrozenBalance = Math.Max(0, w.FrozenBalance - h.Amount);
                w.Balance += h.Amount;
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = w.Id, Type = TransactionType.REFUND, Amount = h.Amount,
                    ReferenceId = tour.Id, Status = "SUCCESS", CreatedAt = DateTimeOffset.UtcNow
                });
                refunded += h.Amount;
            }

            decimal leftover = Math.Max(0, tour.PrizeFundAmount - tour.PrizePaidAmount);
            if (leftover > 0)
            {
                var ownerWallet = wallets[ownerId];
                ownerWallet.FrozenBalance = Math.Max(0, ownerWallet.FrozenBalance - leftover);
                ownerWallet.Balance += leftover;
                tour.PrizePaidAmount = tour.PrizeFundAmount;
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = ownerWallet.Id, Type = TransactionType.REFUND, Amount = leftover,
                    ReferenceId = tour.Id, Status = PrizeFundReturnStatus, CreatedAt = DateTimeOffset.UtcNow
                });
            }
            tour.SettledAt = DateTimeOffset.UtcNow;
            return (refunded, leftover);
        }

        /// <summary>Lệ phí bảng đấu còn đang giữ của từng người (FREEZE - REFUND gắn với bảng đấu), chỉ trong nhóm userIds</summary>
        private async Task<Dictionary<Guid, decimal>> HeldFeesAsync(Guid tournamentId, IEnumerable<Guid> userIds)
        {
            var ids = userIds.Distinct().ToList();
            var walletOwners = await _context.Wallets.AsNoTracking().Where(w => ids.Contains(w.UserId))
                .ToDictionaryAsync(w => w.Id, w => w.UserId);
            var walletIds = walletOwners.Keys.ToList();
            return (await _context.Transactions.AsNoTracking()
                    .Where(t => t.ReferenceId == tournamentId && t.Status == "SUCCESS" && walletIds.Contains(t.WalletId)
                        && (t.Type == TransactionType.FREEZE || t.Type == TransactionType.REFUND))
                    .GroupBy(t => t.WalletId)
                    .Select(g => new { WalletId = g.Key, Amount = g.Sum(t => t.Type == TransactionType.FREEZE ? t.Amount : -t.Amount) })
                    .ToListAsync())
                .Where(x => x.Amount > 0)
                .ToDictionary(x => walletOwners[x.WalletId], x => x.Amount);
        }

        /// <summary>
        /// Hoàn lệ phí đang giữ về đúng ví đã trả (theo giao dịch FREEZE của bảng đấu) cho nhóm người dùng; gọi trong transaction.
        /// Trả về tổng tiền đã hoàn
        /// </summary>
        private async Task<decimal> RefundHeldFeesAsync(Guid tournamentId, IEnumerable<Guid> userIds)
        {
            var held = await HeldFeesAsync(tournamentId, userIds);
            if (held.Count == 0) return 0;
            var wallets = await _walletRepo.GetOrCreateWalletsForUpdateAsync(held.Keys);
            decimal total = 0;
            foreach (var (payerId, amount) in held)
            {
                var w = wallets[payerId];
                w.FrozenBalance = Math.Max(0, w.FrozenBalance - amount);
                w.Balance += amount;
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = w.Id, Type = TransactionType.REFUND, Amount = amount,
                    ReferenceId = tournamentId, Status = "SUCCESS", CreatedAt = DateTimeOffset.UtcNow
                });
                total += amount;
            }
            return total;
        }

        #endregion

        private const string PrizeFundStatus = "PRIZE_FUND";
        private const string PrizeFundReturnStatus = "PRIZE_FUND_RETURN";
        private const string PrizePayoutStatus = "PRIZE_PAYOUT";
        private const string TournamentFeeStatus = "TOURNAMENT_FEE";

        /// <summary>
        /// Trừ tiền thưởng từ ví chủ sân: ưu tiên quỹ đã giữ khi tạo giải; giải tạo trước khi có quỹ thì trừ thẳng số dư
        /// </summary>
        private async Task DeductPrizeFromOwnerAsync(Guid tournamentId, decimal amount, string prizeStatus)
        {
            if (amount <= 0) return;
            var tour = await _context.Tournaments.Include(t => t.Facility).FirstAsync(t => t.Id == tournamentId);
            var ownerWallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(tour.Facility.OwnerId);

            decimal fromFund = Math.Min(amount, Math.Max(0, tour.PrizeFundAmount - tour.PrizePaidAmount));
            ownerWallet.FrozenBalance = Math.Max(0, ownerWallet.FrozenBalance - fromFund);
            ownerWallet.Balance -= amount - fromFund;
            tour.PrizePaidAmount += amount;

            _context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(),
                WalletId = ownerWallet.Id,
                Type = TransactionType.RELEASE,
                Amount = amount,
                ReferenceId = tournamentId,
                Status = PrizePayoutStatus,
                CreatedAt = DateTimeOffset.UtcNow
            });
        }

        /// <summary>
        /// Bảng đấu kết thúc: chuyển phí tham gia đang giữ tạm của người chơi vào ví Ban tổ chức (trừ phí nền tảng),
        /// trả lại chủ sân phần quỹ thưởng chưa dùng của giải cũ (vd giải Ba không được trả tự động)
        /// </summary>
        private async Task SettleTournamentMoneyAsync(Guid tournamentId)
        {
            var tour = await _context.Tournaments.Include(t => t.Facility).FirstAsync(t => t.Id == tournamentId);
            if (tour.SettledAt != null) return;
            var ownerId = tour.Facility.OwnerId;
            var organizerId = tour.OrganizerId;

            // Số phí còn đang giữ của từng ví = tiền đã giữ khi đăng ký - tiền đã hoàn khi hủy đăng ký
            var held = await _context.Transactions.AsNoTracking()
                .Where(t => t.ReferenceId == tournamentId && t.Status == "SUCCESS"
                    && (t.Type == TransactionType.FREEZE || t.Type == TransactionType.REFUND))
                .GroupBy(t => t.WalletId)
                .Select(g => new
                {
                    WalletId = g.Key,
                    Amount = g.Sum(t => t.Type == TransactionType.FREEZE ? t.Amount : -t.Amount)
                })
                .Where(x => x.Amount > 0)
                .ToListAsync();

            var payerUserIds = await _context.Wallets.AsNoTracking()
                .Where(w => held.Select(h => h.WalletId).Contains(w.Id))
                .ToDictionaryAsync(w => w.Id, w => w.UserId);
            var wallets = await _walletRepo.GetOrCreateWalletsForUpdateAsync(payerUserIds.Values.Append(ownerId).Append(organizerId).Distinct());
            var ownerWallet = wallets[ownerId];
            var organizerWallet = wallets[organizerId];

            decimal totalFees = 0;
            foreach (var h in held)
            {
                var payerWallet = wallets[payerUserIds[h.WalletId]];
                payerWallet.FrozenBalance = Math.Max(0, payerWallet.FrozenBalance - h.Amount);
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = payerWallet.Id, Type = TransactionType.RELEASE, Amount = h.Amount,
                    ReferenceId = tournamentId, Status = TournamentFeeStatus, CreatedAt = DateTimeOffset.UtcNow
                });
                totalFees += h.Amount;
            }
            if (totalFees > 0)
            {
                // Lệ phí về Ban tổ chức sau khi trừ phí nền tảng (cùng % với đặt sân)
                tour.PlatformFee = Math.Round(totalFees * await PlatformSettings.GetBookingFeePercentAsync(_context, _configuration) / 100m, 0);
                organizerWallet.Balance += totalFees - tour.PlatformFee;
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = organizerWallet.Id, Type = TransactionType.DEPOSIT, Amount = totalFees - tour.PlatformFee,
                    ReferenceId = tournamentId, Status = TournamentFeeStatus, CreatedAt = DateTimeOffset.UtcNow
                });
            }

            decimal leftover = Math.Max(0, tour.PrizeFundAmount - tour.PrizePaidAmount);
            if (leftover > 0)
            {
                ownerWallet.FrozenBalance = Math.Max(0, ownerWallet.FrozenBalance - leftover);
                ownerWallet.Balance += leftover;
                tour.PrizePaidAmount = tour.PrizeFundAmount;
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = ownerWallet.Id, Type = TransactionType.REFUND, Amount = leftover,
                    ReferenceId = tournamentId, Status = PrizeFundReturnStatus, CreatedAt = DateTimeOffset.UtcNow
                });
            }
            tour.SettledAt = DateTimeOffset.UtcNow;
        }

        /// <summary>
        /// Phân chia giải ngân giải thưởng: Đấu đơn trao trực tiếp cho VĐV, Đấu đội chia đều cho các thành viên trong đội
        /// </summary>
        private async Task DistributePrizePayoutAsync(Guid tournamentId, TournamentParticipant participant, decimal totalPrizeAmount, string prizeStatus)
        {
            var existingPayout = await _context.Transactions
                .AnyAsync(t => t.ReferenceId == tournamentId && t.Type == TransactionType.PAYOUT && t.Status == prizeStatus);

            if (existingPayout) return; // Chống nhận đúp tiền thưởng

            // Tiền thưởng do chủ sân trả: lấy từ quỹ đã giữ khi tạo giải
            await DeductPrizeFromOwnerAsync(tournamentId, totalPrizeAmount, prizeStatus);

            if (participant.TeamId.HasValue)
            {
                var members = await _context.TeamMembers
                    .Where(m => m.TeamId == participant.TeamId.Value && !m.IsDeleted)
                    .OrderBy(m => m.JoinedAt).ThenBy(m => m.Id)
                    .ToListAsync();

                if (members.Any())
                {
                    // Chia xuống số nguyên, phần dư dồn cho người cuối: tổng chia ra đúng bằng quỹ thưởng
                    decimal baseShare = Math.Floor(totalPrizeAmount / members.Count);
                    for (int i = 0; i < members.Count; i++)
                    {
                        var m = members[i];
                        decimal share = i == members.Count - 1 ? totalPrizeAmount - baseShare * (members.Count - 1) : baseShare;
                        var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(m.AccountId);
                        wallet.Balance += share;
                        _context.Wallets.Update(wallet);

                        _context.Transactions.Add(new Transaction
                        {
                            Id = Guid.NewGuid(),
                            WalletId = wallet.Id,
                            Type = TransactionType.PAYOUT,
                            Amount = share,
                            ReferenceId = tournamentId,
                            Status = prizeStatus,
                            CreatedAt = DateTimeOffset.UtcNow
                        });
                    }
                    return;
                }
            }

            if (participant.UserId.HasValue)
            {
                var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(participant.UserId.Value);
                wallet.Balance += totalPrizeAmount;
                _context.Wallets.Update(wallet);

                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(),
                    WalletId = wallet.Id,
                    Type = TransactionType.PAYOUT,
                    Amount = totalPrizeAmount,
                    ReferenceId = tournamentId,
                    Status = prizeStatus,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            }
        }

        /// <summary>
        /// Trả về trạng thái trống các ca chưa tới giờ đang giữ (Reserved) riêng cho các trận được chọn,
        /// trừ ca vẫn đang được 1 trận khác chưa kết thúc giữ. Ca thuộc khung giờ của giải (TournamentId) giữ nguyên
        /// </summary>
        private async Task ReleaseFutureReservedSlotsAsync(IQueryable<BracketMatch> matches)
        {
            var now = DateTimeOffset.UtcNow;
            var slotIds = await matches.Where(m => m.CourtSlotId != null).Select(m => m.CourtSlotId!.Value).Distinct().ToListAsync();
            if (slotIds.Count == 0) return;

            await _context.CourtSlots
                .Where(s => slotIds.Contains(s.Id) && s.Status == CourtSlotStatus.Reserved && s.StartTime > now && s.TournamentId == null
                    && !_context.BracketMatches.Any(m => m.CourtSlotId == s.Id && !m.IsDeleted && m.Status != "FINISHED"
                        && !m.Tournament.IsDeleted && m.Tournament.Status != TournamentStatus.FINISHED && m.Tournament.Status != TournamentStatus.CANCELLED))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, CourtSlotStatus.Available));
        }

        /// <summary>
        /// Giải kết thúc / bị hủy / bị xóa: trả mọi ca chưa tới giờ của giải - ca giữ cho từng trận và khung giờ đã giữ cho giải (court-blocks).
        /// Chốt luôn tiền thuê sân còn giữ: ca đã đá về chủ sân, ca chưa đá hoàn Ban tổ chức theo mốc hủy đặt sân
        /// (giải chưa được duyệt thì hoàn 100%). Trả về số ca giữ chỗ đã được mở lại.
        /// finishedEarly: giải đã nhập chung kết. Ban tổ chức không phải chủ sân thì ca thuê chưa đá không được trả: vẫn giữ cho giải,
        /// không hoàn tiền thuê, job chuyển tiền cho chủ sân khi ca qua giờ
        /// </summary>
        private async Task<int> ReleaseTournamentCourtTimeAsync(Guid tournamentId, decimal? rentRefundPercent = null, decimal minRentRefundPercent = 0, bool finishedEarly = false)
        {
            await ReleaseFutureReservedSlotsAsync(_context.BracketMatches.Where(m => m.TournamentId == tournamentId));

            var now = DateTimeOffset.UtcNow;
            // Yêu cầu cơ sở phụ chưa được đồng ý: chưa dùng ngày nào nên hoàn 100%
            foreach (var pending in await _context.TournamentFacilities.Where(f => f.TournamentId == tournamentId && !f.IsDeleted && f.Status == TournamentFacilityStatuses.Pending).ToListAsync())
                await ReturnFacilitySlotsAsync(pending, TournamentFacilityStatuses.Withdrawn, now);
            var rentals = await TournamentRentalHelper.HeldAsync(_context, tournamentId);
            bool keepRented = false;
            if (rentals.Count > 0)
            {
                var approval = await _context.Tournaments.Where(t => t.Id == tournamentId).Select(t => t.ApprovalStatus).FirstAsync();
                if (approval == TournamentApprovalStatuses.Approved)
                {
                    // Chỉ ca thuê của người khác mới có dòng tiền thuê (giải của chủ sân thuê thêm cơ sở phụ cũng vậy)
                    keepRented = finishedEarly;
                    // Ca đã qua giờ: về chủ sân như job chuyển tiền thuê (cơ sở đang bị khóa thì hoàn 100% Ban tổ chức); ca chưa tới giờ: theo tham số
                    var ended = rentals.Where(r => r.CourtSlot.EndTime <= now).ToList();
                    await SettleEndedRentalsAsync(ended, now);
                    if (!keepRented)
                        await TournamentRentalHelper.SettleAsync(_context, _walletRepo, _configuration, rentals.Except(ended).ToList(), now, rentRefundPercent, minRentRefundPercent);
                }
                else await TournamentRentalHelper.SettleAsync(_context, _walletRepo, _configuration, rentals, now, 100m);
                await _context.SaveChangesAsync();
            }
            return await _context.CourtSlots
                .Where(s => s.TournamentId == tournamentId && s.Status == CourtSlotStatus.Reserved && s.StartTime > now
                    && (!keepRented || !_context.TournamentCourtRentals.Any(r => r.CourtSlotId == s.Id && r.TournamentId == tournamentId && !r.IsDeleted && r.Status == TournamentRentalStatuses.Held))
                    && !_context.BracketMatches.Any(m => m.CourtSlotId == s.Id && !m.IsDeleted && m.Status != "FINISHED"
                        && !m.Tournament.IsDeleted && m.Tournament.Status != TournamentStatus.FINISHED && m.Tournament.Status != TournamentStatus.CANCELLED))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, CourtSlotStatus.Available).SetProperty(x => x.TournamentId, (Guid?)null));
        }

        public async Task<ApiResponse<object?>> AssignMatchCourtAsync(Guid ownerId, Guid matchId, Guid courtSlotId, bool isAdmin = false)
        {
            var match = await _context.BracketMatches
                .Include(m => m.Tournament).ThenInclude(t => t.Facility)
                .FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);

            if (match == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Trận đấu không tồn tại." };

            if (match.Tournament.OrganizerId != ownerId && !isAdmin)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền phân sân cho trận đấu của giải này." };
            if (match.Tournament.Status == TournamentStatus.CANCELLED)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Giải đấu đã bị hủy." };
            if (!isAdmin && match.Tournament.IsLocked)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Giải đấu đang bị Quản trị viên tạm khóa." };

            if (match.Status == "FINISHED")
                return new ApiResponse<object?> { StatusCode = 400, Message = "Trận đấu đã kết thúc, không thể phân sân." };

            if (match.CourtSlotId == courtSlotId && match.StartTime == null)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Trận đấu đã được phân vào ca sân này." };

            var courtSlot = await _context.CourtSlots.Include(s => s.Court)
                .FirstOrDefaultAsync(s => s.Id == courtSlotId && !s.IsDeleted && !s.Court.IsDeleted);
            if (courtSlot == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Khung giờ / Sân đấu không tồn tại." };

            if (!await IsTournamentFacilityAsync(match.Tournament, courtSlot.Court.FacilityId))
                return new ApiResponse<object?> { StatusCode = 400, Message = "Sân đấu được chọn không thuộc cơ sở tổ chức giải này." };

            if (courtSlot.Court.CategoryId != match.Tournament.CategoryId)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Sân đấu được chọn không cùng môn với giải này." };
            var currentCourtId = match.CourtSlotId == null ? null
                : await _context.CourtSlots.Where(s => s.Id == match.CourtSlotId).Select(s => (Guid?)s.CourtId).FirstOrDefaultAsync();
            var courtChangeError = await CourtChangeErrorAsync(match.Tournament, currentCourtId, courtSlot.CourtId, courtSlot.Court.Name);
            if (courtChangeError != null) return new ApiResponse<object?> { StatusCode = 400, Message = courtChangeError };

            if (courtSlot.StartTime <= DateTimeOffset.UtcNow)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Ca sân đã bắt đầu hoặc đã qua, hãy chọn ca khác." };

            bool heldByOtherMatch = await SlotHoldRules.IsHeldByMatchAsync(_context, courtSlotId, matchId);
            if (heldByOtherMatch)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Ca sân đã được giữ cho trận đấu khác." };
            // Trận khác đặt giờ riêng chồng lên ca này trên cùng sân
            var slotConflicts = await SlotHoldRules.CourtConflictsAsync(_context, courtSlot.CourtId, courtSlot.StartTime, courtSlot.EndTime, matchId);
            if (slotConflicts.Count > 0)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Ca sân trùng giờ với trận khác trên sân này: {string.Join(", ", slotConflicts)}." };
            var (playerClash, restWarnings) = await PlayerClashAsync(match, courtSlot.Court.FacilityId, courtSlot.StartTime, courtSlot.EndTime);
            if (playerClash != null) return new ApiResponse<object?> { StatusCode = 400, Message = playerClash };

            // BTC không phải chủ sân: chỉ xếp trận vào ca chính BTC đã đặt và trả tiền thuê sân qua hệ thống
            bool bookedByOrganizer = courtSlot.Status == CourtSlotStatus.Booked && await _context.Bookings.AnyAsync(b => b.CourtSlotId == courtSlotId && !b.IsDeleted
                && b.HostId == match.Tournament.OrganizerId && (b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN));
            if (!bookedByOrganizer && match.Tournament.Facility.OwnerId != match.Tournament.OrganizerId)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Ban tổ chức chỉ được xếp trận vào ca sân mình đã đặt tại cơ sở này. Hãy đặt sân trước rồi xếp trận." };
            // Ca nằm trong khung giờ đã giữ cho chính giải này
            bool inOwnBlock = courtSlot.Status == CourtSlotStatus.Reserved && courtSlot.TournamentId == match.TournamentId;
            // Khung giờ của giải khác còn đang diễn ra
            bool blockedByOtherTournament = courtSlot.Status == CourtSlotStatus.Reserved && courtSlot.TournamentId.HasValue && !inOwnBlock
                && await SlotHoldRules.IsTournamentActiveAsync(_context, courtSlot.TournamentId.Value);
            // Ca Reserved còn dùng được: trong khung giờ của giải, hoặc "mồ côi" (trận / giải giữ ca đã xong hoặc bị xóa)
            bool orphanReserved = courtSlot.Status == CourtSlotStatus.Reserved && !heldByOtherMatch && !blockedByOtherTournament;

            if (blockedByOtherTournament)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Khung giờ này đã được giữ cho giải đấu khác." };

            // Ca phải còn trống: không có khách đặt, không bảo trì, không bị trận khác giữ (trừ ca BTC đã đặt)
            if (!bookedByOrganizer && courtSlot.Status != CourtSlotStatus.Available && !orphanReserved)
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = courtSlot.Status switch
                    {
                        CourtSlotStatus.Booked or CourtSlotStatus.Locking => "Ca sân đã có khách đặt, hãy chọn ca khác hoặc hủy đơn của khách trước.",
                        CourtSlotStatus.Reserved => "Ca sân đã được giữ cho trận đấu khác.",
                        _ => "Ca sân đang khóa / bảo trì, hãy mở lại ca hoặc chọn ca khác."
                    }
                };

            var keepTournamentId = inOwnBlock ? courtSlot.TournamentId : null;

            using var transaction = await _context.Database.BeginTransactionAsync();

            // Giữ ca mới (cập nhật có điều kiện để 2 request cùng lúc không giữ trùng 1 ca); ca BTC đã đặt thì giữ nguyên đơn đặt sân
            int reserved = bookedByOrganizer ? 1 : await _context.CourtSlots
                .Where(s => s.Id == courtSlotId && (s.Status == CourtSlotStatus.Available || (orphanReserved && s.Status == CourtSlotStatus.Reserved)))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, CourtSlotStatus.Reserved).SetProperty(x => x.TournamentId, keepTournamentId));
            if (reserved == 0)
            {
                await transaction.RollbackAsync();
                return new ApiResponse<object?> { StatusCode = 409, Message = "Ca sân vừa được người khác đặt / giữ, hãy chọn ca khác." };
            }

            // Ca cũ: nếu thuộc khung giờ của giải thì vẫn giữ cho giải; ngược lại trả về trống khi không còn trận nào khác dùng
            if (match.CourtSlotId.HasValue)
            {
                var oldSlotId = match.CourtSlotId.Value;
                bool usedByOther = await SlotHoldRules.IsHeldByMatchAsync(_context, oldSlotId, matchId);
                if (!usedByOther)
                {
                    await _context.CourtSlots
                        .Where(s => s.Id == oldSlotId && s.Status == CourtSlotStatus.Reserved && s.TournamentId == null)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, CourtSlotStatus.Available));
                }
            }

            bool rescheduled = match.CourtSlotId.HasValue;
            match.CourtSlotId = courtSlotId;
            // Phân theo ca: trận chiếm trọn ca, bỏ giờ tự đặt trước đó (nếu có)
            match.StartTime = null;
            match.EndTime = null;
            ResetToPlan(match);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            await NotifyMatchScheduleAsync(match, rescheduled, courtSlot.StartTime, courtSlot.Court.Name);

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = "Phân sân thi đấu cho trận thành công." + RestNote(restWarnings),
                Data = new
                {
                    matchId = match.Id,
                    courtSlotId = courtSlot.Id,
                    courtName = courtSlot.Court.Name,
                    startTime = courtSlot.StartTime,
                    endTime = courtSlot.EndTime,
                    warnings = restWarnings
                }
            };
        }

        /// <summary>Ban tổ chức xếp lại giờ bằng tay: giờ mới là giờ dự kiến, bỏ lượt gọi trận cũ (nếu có)</summary>
        private static void ResetToPlan(BracketMatch match)
        {
            match.PlannedStartTime = null;
            match.CalledAt = null;
            match.SuggestedCourtId = null;
        }

        private static string RestNote(List<string> warnings) => warnings.Count == 0 ? "" : $" Lưu ý: {string.Join("; ", warnings)}.";

        /// <summary>Báo lịch thi đấu cho 2 bên của trận (đội: mọi thành viên đã đăng ký)</summary>
        private async Task NotifyMatchScheduleAsync(BracketMatch match, bool rescheduled, DateTimeOffset start, string courtName)
        {
            var sideIds = new[] { match.Participant1Id, match.Participant2Id }.Where(x => x.HasValue).Select(x => x!.Value).ToList();
            if (sideIds.Count > 0)
            {
                var sides = await _context.TournamentParticipants.AsNoTracking().Where(p => sideIds.Contains(p.Id))
                    .Select(p => new { p.UserId, p.TeamId }).ToListAsync();
                var teamIds = sides.Where(s => s.TeamId.HasValue).Select(s => s.TeamId!.Value).ToList();
                var userIds = sides.Where(s => s.UserId.HasValue).Select(s => s.UserId!.Value)
                    .Concat(await _context.TournamentParticipants.AsNoTracking()
                        .Where(p => p.TournamentId == match.TournamentId && !p.IsDeleted && p.TeamId != null && teamIds.Contains(p.TeamId.Value) && p.UserId != null)
                        .Select(p => p.UserId!.Value).ToListAsync())
                    .Distinct().ToList();
                await NotifyTournamentAsync(userIds, rescheduled ? "Trận đấu đổi lịch" : "Có lịch thi đấu",
                    $"{match.Tournament.Name} - {match.RoundName}: thi đấu lúc {VietnamTime.Format(start)} tại {courtName}.", match.TournamentId, match.Id);
            }
        }

        /// <summary>Thời lượng 1 trận khi Ban tổ chức tự đặt giờ (phút)</summary>
        public const int MinMatchMinutes = 5;
        public const int MaxMatchMinutes = 720;
        /// <summary>Giờ nghỉ tối đa giữa 2 trận liền nhau trên cùng sân khi tự xếp lịch (phút)</summary>
        public const int MaxBreakMinutes = 240;

        private static DateTimeOffset RoundUpMinutes(DateTimeOffset t, int step)
        {
            var ticks = TimeSpan.FromMinutes(step).Ticks;
            return new DateTimeOffset((t.UtcTicks + ticks - 1) / ticks * ticks, TimeSpan.Zero);
        }

        /// <summary>
        /// Ca sân trận của giải được dùng: ca giữ cho giải (Reserved, TournamentId = giải), ca đang giữ cho 1 trận của giải,
        /// hoặc ca Ban tổ chức đã đặt và trả tiền tại cơ sở; sân con cùng môn, thuộc cơ sở chính hoặc cơ sở phụ đã được chủ sân đồng ý
        /// </summary>
        /// <summary>Các sân con đã chọn cho giải: có ca giữ cho giải / ca Ban tổ chức đã đặt, hoặc đang có trận của giải</summary>
        private Task<List<Guid>> TournamentCourtIdsAsync(Tournament tour) =>
            MatchUsableSlots(tour).Select(s => s.CourtId)
                .Union(_context.BracketMatches.Where(m => m.TournamentId == tour.Id && !m.IsDeleted && m.CourtSlot != null).Select(m => m.CourtSlot!.CourtId))
                .Distinct().ToListAsync();

        /// <summary>
        /// Đổi sân cho trận đã xếp: chỉ sang các sân đã chọn cho giải; giải chỉ có 1 sân thì chỉ đổi giờ, không đổi sân.
        /// Trận chưa xếp sân / giữ nguyên sân: không kiểm tra. null = hợp lệ
        /// </summary>
        private async Task<string?> CourtChangeErrorAsync(Tournament tour, Guid? currentCourtId, Guid newCourtId, string courtName)
        {
            if (tour.ClosedCourtIds.Contains(newCourtId)) return $"{courtName} đang tạm ngưng dùng cho giải này. Hãy mở lại sân trước khi xếp trận.";
            if (currentCourtId == null || currentCourtId == newCourtId) return null;
            var courtIds = await TournamentCourtIdsAsync(tour);
            if (courtIds.Count <= 1) return "Giải chỉ có 1 sân nên chỉ đổi được giờ thi đấu, không đổi được sân.";
            if (!courtIds.Contains(newCourtId))
                return $"{courtName} không nằm trong các sân đã chọn cho giải (sân giữ cho giải / Ban tổ chức đã đặt). Chỉ đổi sang các sân của giải.";
            return null;
        }

        private IQueryable<CourtSlot> MatchUsableSlots(Tournament tour) =>
            _context.CourtSlots.Where(s => !s.IsDeleted && !s.Court.IsDeleted && s.Court.CategoryId == tour.CategoryId
                && (s.Court.FacilityId == tour.FacilityId || !s.Court.Facility.IsLocked && _context.TournamentFacilities.Any(f => f.TournamentId == tour.Id && f.FacilityId == s.Court.FacilityId
                    && !f.IsDeleted && f.Status == TournamentFacilityStatuses.Approved))
                && ((s.Status == CourtSlotStatus.Reserved && (s.TournamentId == tour.Id
                        || (s.TournamentId == null && _context.BracketMatches.Any(m => m.CourtSlotId == s.Id && m.TournamentId == tour.Id && !m.IsDeleted))))
                    || (s.Status == CourtSlotStatus.Booked && _context.Bookings.Any(b => b.CourtSlotId == s.Id && !b.IsDeleted && b.HostId == tour.OrganizerId
                        && (b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN)))));

        /// <summary>
        /// Ca đang giữ riêng cho 1 trận (Reserved, chưa thuộc khung giờ giải) mà trận đặt giờ riêng trải qua: đưa vào khung giờ của giải
        /// để giữ tới khi giải kết thúc và được trả cùng các ca khác của giải
        /// </summary>
        private Task<int> AdoptCoveredSlotsAsync(Guid tournamentId, Guid courtId, DateTimeOffset start, DateTimeOffset end) =>
            _context.CourtSlots.Where(s => s.CourtId == courtId && !s.IsDeleted && s.Status == CourtSlotStatus.Reserved && s.TournamentId == null
                    && s.StartTime < end && start < s.EndTime)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.TournamentId, (Guid?)tournamentId));

        /// <summary>
        /// Ban tổ chức sửa giờ 1 trận đã xếp: endTime bỏ trống = giữ thời lượng hiện tại, courtId bỏ trống = giữ sân hiện tại.
        /// Kiểm tra như tự đặt giờ (ScheduleMatchTimeAsync)
        /// </summary>
        public async Task<ApiResponse<object?>> RescheduleMatchAsync(Guid actorId, Guid matchId, DateTimeOffset startTime, DateTimeOffset? endTime, Guid? courtId, bool isAdmin = false)
        {
            var current = await _context.BracketMatches.AsNoTracking().Where(m => m.Id == matchId && !m.IsDeleted)
                .Select(m => new { CourtId = (Guid?)m.CourtSlot!.CourtId, Start = m.StartTime ?? (DateTimeOffset?)m.CourtSlot!.StartTime, End = m.EndTime ?? (DateTimeOffset?)m.CourtSlot!.EndTime, HasSlot = m.CourtSlotId != null })
                .FirstOrDefaultAsync();
            if (current == null) return Res(404, "Trận đấu không tồn tại.");
            if (!current.HasSlot && (courtId == null || endTime == null))
                return Res(400, "Trận chưa được xếp sân: cần gửi đủ courtId, startTime và endTime.");
            var end = endTime ?? startTime + (current.End!.Value - current.Start!.Value);
            return await ScheduleMatchTimeAsync(actorId, matchId, courtId ?? current.CourtId!.Value, startTime, end, isAdmin);
        }

        /// <summary>
        /// Ban tổ chức tự đặt giờ trận trên 1 sân con: khung [startTime, endTime) phải nằm trọn trong các ca liền nhau của sân mà giải dùng được
        /// (ca giữ cho giải / ca BTC đã đặt), không chồng giờ trận khác trên sân, đấu thủ và trọng tài của trận không bị trùng giờ.
        /// Giờ trận không cần khớp giờ ca, 1 ca chứa được nhiều trận, 1 trận trải được qua nhiều ca. Tiền thuê sân vẫn tính theo ca
        /// </summary>
        public async Task<ApiResponse<object?>> ScheduleMatchTimeAsync(Guid actorId, Guid matchId, Guid courtId, DateTimeOffset startTime, DateTimeOffset endTime, bool isAdmin = false)        {
            var match = await _context.BracketMatches.Include(m => m.Tournament).Include(m => m.CourtSlot)
                .FirstOrDefaultAsync(m => m.Id == matchId && !m.IsDeleted);
            if (match == null) return Res(404, "Trận đấu không tồn tại.");
            var tour = match.Tournament;
            if (tour.OrganizerId != actorId && !isAdmin) return Res(403, "Bạn không có quyền phân sân cho trận đấu của giải này.");
            if (tour.Status == TournamentStatus.CANCELLED) return Res(400, "Giải đấu đã bị hủy.");
            if (!isAdmin && tour.IsLocked) return Res(403, "Giải đấu đang bị Quản trị viên tạm khóa.");
            if (match.Status == "FINISHED") return Res(400, "Trận đấu đã kết thúc, không thể phân sân.");
            var minutes = (endTime - startTime).TotalMinutes;
            if (minutes < MinMatchMinutes || minutes > MaxMatchMinutes)
                return Res(400, $"Thời lượng trận phải từ {MinMatchMinutes} đến {MaxMatchMinutes} phút (giờ kết thúc sau giờ bắt đầu).");
            if (startTime <= DateTimeOffset.UtcNow) return Res(400, "Giờ bắt đầu trận phải ở tương lai.");
            var court = await _context.Courts.AsNoTracking().Where(c => c.Id == courtId && !c.IsDeleted)
                .Select(c => new { c.Name, c.FacilityId, c.CategoryId }).FirstOrDefaultAsync();
            if (court == null) return Res(404, "Sân đấu không tồn tại.");
            if (!await IsTournamentFacilityAsync(tour, court.FacilityId)) return Res(400, "Sân đấu được chọn không thuộc cơ sở tổ chức giải này.");
            if (court.CategoryId != tour.CategoryId) return Res(400, "Sân đấu được chọn không cùng môn với giải này.");
            var courtChangeError = await CourtChangeErrorAsync(tour, match.CourtSlot?.CourtId, courtId, court.Name);
            if (courtChangeError != null) return Res(400, courtChangeError);
            string window = $"{VietnamTime.Format(startTime)} - {VietnamTime.ToVietnam(endTime):HH:mm}";

            await using var tx = await _context.Database.BeginTransactionAsync();
            // Khóa dòng sân: 2 lượt xếp cùng lúc trên 1 sân không chồng giờ nhau
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Courts\" WHERE \"Id\" = {courtId} FOR UPDATE");

            var slots = await MatchUsableSlots(tour).Where(s => s.CourtId == courtId && s.StartTime < endTime && s.EndTime > startTime)
                .OrderBy(s => s.StartTime).Select(s => new { s.Id, s.StartTime, s.EndTime }).ToListAsync();
            var covered = startTime;
            foreach (var s in slots)
            {
                if (s.StartTime > covered) break;
                if (s.EndTime > covered) covered = s.EndTime;
            }
            if (covered < endTime)
                return Res(400, $"Khung {window} trên {court.Name} chưa nằm trọn trong các ca giải đã giữ / Ban tổ chức đã đặt. Hãy giữ thêm ca hoặc chọn giờ khác.");

            var conflicts = await SlotHoldRules.CourtConflictsAsync(_context, courtId, startTime, endTime, matchId);
            if (conflicts.Count > 0) return Res(400, $"Khung {window} trùng giờ với trận khác trên {court.Name}: {string.Join(", ", conflicts)}.");

            var (playerClash, restWarnings) = await PlayerClashAsync(match, court.FacilityId, startTime, endTime);
            if (playerClash != null) return Res(400, playerClash);

            var refereeIds = await _context.MatchOfficials.Where(o => o.BracketMatchId == matchId && !o.IsDeleted).Select(o => o.TournamentStaffId).ToListAsync();
            if (refereeIds.Count > 0)
            {
                var refBusy = await _context.MatchOfficials.Where(o => refereeIds.Contains(o.TournamentStaffId) && !o.IsDeleted && o.BracketMatchId != matchId
                        && o.BracketMatch.Status != "FINISHED" && o.BracketMatch.CourtSlot != null
                        && (o.BracketMatch.StartTime ?? o.BracketMatch.CourtSlot.StartTime) < endTime && startTime < (o.BracketMatch.EndTime ?? o.BracketMatch.CourtSlot.EndTime))
                    .Select(o => o.Staff.FullName).Distinct().ToListAsync();
                if (refBusy.Count > 0) return Res(400, $"Trọng tài của trận đã có trận khác cùng giờ: {string.Join(", ", refBusy)}.");
            }

            // Ca cũ giữ riêng cho trận mà giờ mới không còn dùng tới: trả về trống khi không còn trận nào khác dùng
            var oldSlot = match.CourtSlot;
            if (oldSlot != null && !(oldSlot.CourtId == courtId && oldSlot.StartTime < endTime && startTime < oldSlot.EndTime)
                && !await SlotHoldRules.IsHeldByMatchAsync(_context, oldSlot.Id, matchId))
                await _context.CourtSlots.Where(s => s.Id == oldSlot.Id && s.Status == CourtSlotStatus.Reserved && s.TournamentId == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, CourtSlotStatus.Available));

            await AdoptCoveredSlotsAsync(tour.Id, courtId, startTime, endTime);
            bool rescheduled = match.CourtSlotId.HasValue;
            match.CourtSlotId = slots.First(s => s.StartTime <= startTime && startTime < s.EndTime).Id;
            match.StartTime = startTime;
            match.EndTime = endTime;
            ResetToPlan(match);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            await NotifyMatchScheduleAsync(match, rescheduled, startTime, court.Name);
            return Res(200, "Đặt giờ thi đấu cho trận thành công." + RestNote(restWarnings), new
            {
                matchId = match.Id, courtId, courtName = court.Name, courtSlotId = match.CourtSlotId, startTime, endTime, warnings = restWarnings
            });
        }


        #endregion
    }
}
