using SEP490_SPORTNEXUS_BE.Services.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// LFG (Looking For Group) - Ghép kèo: chủ kèo đặt sân rồi tìm thêm người chơi (Flash Claim: ai nhận trước được suất).
    /// Tiền: chủ kèo trả 100% tiền sân khi tạo kèo; mỗi người vào kèo bị tạm giữ phần chia đều tiền sân (tiền sân / tổng số người) trong ví của mình.
    /// Kèo phải đủ người và trả đủ tiền trước giờ chơi 48 giờ, không thì hệ thống tự hủy và hoàn 100% (BookingSettlementService).
    /// Hủy kèo / hủy suất theo mốc chốt 48 giờ: xem LfgRules. Check-in hoặc quá giờ chơi thì tiền giữ được tính vào tiền sân (đơn của chủ kèo), chủ kèo được hoàn phần đó (xem LfgEscrowHelper).
    /// Nhóm bạn bè: chủ kèo / người nhận suất có thể kéo theo tài khoản bạn bè. Chế độ SELF: mỗi bạn được giữ chỗ (INVITED)
    /// và tự xác nhận, trả phần mình trong 24 giờ; chế độ PAYER: người mời trả hộ (tiền cộng vào phần của người mời).
    /// Kèo đối kháng (SideSize): chia phe A (phe chủ kèo) / B, mỗi phe tối đa SideSize người.
    /// </summary>
    public partial class LfgService : ILfgService
    {
        private const int MaxSlots = 30;
        private const int MaxSideSize = 15;
        /// <summary>Số ca liên tiếp tối đa của 1 kèo (vd 6 ca x 2 tiếng)</summary>
        private static int MaxLfgCourtSlots => RuntimeSettings.Int(SettingKeys.LfgMaxCourtSlots);
        private const int MaxFriends = 20;
        /// <summary>Thời gian bạn được mời có để tự xác nhận và trả tiền</summary>
        public static TimeSpan InviteWindow => RuntimeSettings.Hours(SettingKeys.LfgInviteWindowHours);
        public const string PayModeSelf = "SELF";
        public const string PayModePayer = "PAYER";

        private readonly ApplicationDbContext _context;
        private readonly ILfgCardRepository _lfgRepo;
        private readonly IWalletRepository _walletRepo;
        private readonly IBookingService _bookingService;
        private readonly INotificationService _notificationService;
        private readonly ILogger<LfgService> _logger;
        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;
        private readonly IEmailSender _emailSender;

        public LfgService(ApplicationDbContext context, ILfgCardRepository lfgRepo, IWalletRepository walletRepo,
            IBookingService bookingService, INotificationService notificationService, ILogger<LfgService> logger,
            Microsoft.Extensions.Configuration.IConfiguration configuration, IEmailSender emailSender)
        {
            _configuration = configuration;
            _emailSender = emailSender;
            _context = context;
            _lfgRepo = lfgRepo;
            _walletRepo = walletRepo;
            _bookingService = bookingService;
            _notificationService = notificationService;
            _logger = logger;
        }

        internal static readonly Expression<Func<LfgCard, LfgCardSummaryResponse>> ToSummary = c => new LfgCardSummaryResponse
        {
            Id = c.Id,
            BookingId = c.BookingId,
            HostId = c.HostId,
            HostName = c.Host.FullName,
            HostAvatarUrl = c.Host.AvatarUrl,
            HostFairPlayScore = c.Host.FairPlayScore,
            FacilityId = c.Booking.CourtSlot.Court.FacilityId,
            FacilityName = c.Booking.CourtSlot.Court.Facility.Name,
            FacilityAddress = c.Booking.CourtSlot.Court.Facility.StreetAddress,
            Latitude = GeoSql.Latitude(c.Booking.CourtSlot.Court.Facility.Location),
            Longitude = GeoSql.Longitude(c.Booking.CourtSlot.Court.Facility.Location),
            CourtId = c.Booking.CourtSlot.CourtId,
            CourtName = c.Booking.CourtSlot.Court.Name,
            SportCategoryId = c.Booking.CourtSlot.Court.CategoryId,
            SportName = c.Booking.CourtSlot.Court.Category.Name,
            StartTime = c.Booking.CourtSlot.StartTime,
            EndTime = c.Booking.CourtSlot.EndTime,
            SkillLevelTag = c.SkillLevelTag,
            Description = c.Description,
            TotalSlots = c.TotalSlots,
            RemainingSlots = c.SlotsNeeded,
            SideSize = c.SideSize,
            Format = c.SideSize != null ? c.SideSize.Value.ToString() + "v" + c.SideSize.Value.ToString() : null,
            HostTeamId = c.HostTeamId,
            HostTeamName = c.HostTeam != null ? c.HostTeam.Name : null,
            ChallengerTeamId = c.ChallengerTeamId,
            ChallengerTeamName = c.ChallengerTeam != null ? c.ChallengerTeam.Name : null,
            PricePerPerson = c.PricePerPerson,
            RequireApproval = c.RequireApproval,
            Status = c.Status.ToString(),
            IsStarted = c.Booking.CourtSlot.StartTime <= DateTimeOffset.UtcNow,
            LockAt = c.Booking.CourtSlot.StartTime.AddMinutes(-LfgRules.LockMinutes),
            IsLocked = c.Booking.CourtSlot.StartTime.AddMinutes(-LfgRules.LockMinutes) <= DateTimeOffset.UtcNow,
            HostCancelUntil = c.Booking.CourtSlot.StartTime.AddMinutes(-LfgRules.LockMinutes),
            CreatedAt = c.CreatedAt
        };

        // =========================================================================
        // XEM KÈO
        // =========================================================================

        public async Task<ApiResponse<PagedResponse<LfgCardSummaryResponse>?>> SearchAsync(LfgSearchRequest r, Guid? viewerId = null)
        {
            var error = ValidateSearch(r);
            if (error != null) return Fail<PagedResponse<LfgCardSummaryResponse>?>(400, error);

            int page = r.Page < 1 ? 1 : r.Page;
            int pageSize = r.PageSize < 1 ? 10 : Math.Min(r.PageSize, 50);
            var now = DateTimeOffset.UtcNow;
            bool hasLocation = r.Lat.HasValue && r.Lng.HasValue;
            var userPoint = hasLocation ? new Point(r.Lng!.Value, r.Lat!.Value) { SRID = 4326 } : null;

            // Chỉ hiện kèo đang mở, còn suất, chưa tới giờ chơi và booking chưa bị hủy
            var query = _context.LfgCards.AsNoTracking().Where(c => !c.IsDeleted
                && c.Status == LfgCardStatus.PENDING && c.SlotsNeeded > 0
                && c.Booking.Status != BookingStatus.CANCELLED
                && c.Booking.CourtSlot.StartTime > now
                // Cơ sở bị Admin khóa / tạm ngưng do khiếu nại / chủ sân bị khóa: không hiện kèo để người lạ không trả tiền vào
                && !c.Booking.CourtSlot.Court.Facility.IsLocked && !c.Booking.CourtSlot.Court.Facility.IsSuspended
                && c.Booking.CourtSlot.Court.Facility.Owner.IsActive);
            // Người xem không thấy kèo do chính mình tạo (xem ở "Kèo của tôi")
            if (viewerId.HasValue) query = query.Where(c => c.HostId != viewerId.Value);

            if (r.CategoryId.HasValue) query = query.Where(c => c.Booking.CourtSlot.Court.CategoryId == r.CategoryId.Value);
            if (r.SideSize.HasValue) query = query.Where(c => c.SideSize == r.SideSize.Value);
            if (r.FromTime.HasValue)
            {
                var from = r.FromTime.Value.ToUniversalTime();
                query = query.Where(c => c.Booking.CourtSlot.StartTime >= from);
            }
            if (r.ToTime.HasValue)
            {
                var to = r.ToTime.Value.TimeOfDay == TimeSpan.Zero ? r.ToTime.Value.AddDays(1).ToUniversalTime() : r.ToTime.Value.ToUniversalTime();
                query = query.Where(c => c.Booking.CourtSlot.StartTime < to);
            }
            if (r.MaxPricePerPerson.HasValue) query = query.Where(c => c.PricePerPerson <= r.MaxPricePerPerson.Value);
            if (r.MinRemainingSlots.HasValue) query = query.Where(c => c.SlotsNeeded >= r.MinRemainingSlots.Value);
            if (!string.IsNullOrWhiteSpace(r.SkillLevelTag))
            {
                var skill = $"%{r.SkillLevelTag.Trim()}%";
                query = query.Where(c => c.SkillLevelTag != null && EF.Functions.ILike(c.SkillLevelTag, skill));
            }
            if (!string.IsNullOrWhiteSpace(r.Keyword))
            {
                var kw = $"%{r.Keyword.Trim()}%";
                query = query.Where(c => EF.Functions.ILike(c.Booking.CourtSlot.Court.Facility.Name, kw)
                    || (c.Booking.CourtSlot.Court.Facility.StreetAddress != null && EF.Functions.ILike(c.Booking.CourtSlot.Court.Facility.StreetAddress, kw))
                    || (c.Description != null && EF.Functions.ILike(c.Description, kw)));
            }
            if (hasLocation)
            {
                query = query.Where(c => c.Booking.CourtSlot.Court.Facility.Location != null);
                if (r.RadiusKm.HasValue)
                {
                    var meters = r.RadiusKm.Value * 1000;
                    query = query.Where(c => EF.Functions.IsWithinDistance(c.Booking.CourtSlot.Court.Facility.Location!, userPoint!, meters, true));
                }
            }

            var sort = (r.SortBy ?? "soonest").Trim().ToLowerInvariant();
            IOrderedQueryable<LfgCard> ordered = sort switch
            {
                "nearest" => query.OrderBy(c => EF.Functions.Distance(c.Booking.CourtSlot.Court.Facility.Location!, userPoint!, true)),
                "price_asc" => query.OrderBy(c => c.PricePerPerson),
                "newest" => query.OrderByDescending(c => c.CreatedAt),
                _ => query.OrderBy(c => c.Booking.CourtSlot.StartTime)
            };

            int total = await query.CountAsync();
            var items = await ordered.ThenBy(c => c.Id).Skip((page - 1) * pageSize).Take(pageSize).Select(ToSummary).ToListAsync();
            if (hasLocation)
            {
                // Khoảng cách tới người dùng của các kèo trong trang, tính trong PostGIS (ST_Distance trên geography, mét)
                var pageIds = items.Select(i => i.Id).ToList();
                var meters = await _context.LfgCards.AsNoTracking()
                    .Where(c => pageIds.Contains(c.Id) && c.Booking.CourtSlot.Court.Facility.Location != null)
                    .Select(c => new { c.Id, Meters = EF.Functions.Distance(c.Booking.CourtSlot.Court.Facility.Location!, userPoint!, true) })
                    .ToDictionaryAsync(x => x.Id, x => x.Meters);
                foreach (var i in items)
                    if (meters.TryGetValue(i.Id, out var m)) i.DistanceKm = Math.Round(m / 1000, 2);
            }

            return new ApiResponse<PagedResponse<LfgCardSummaryResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Hiện chưa có kèo nào phù hợp" : "Success",
                Data = new PagedResponse<LfgCardSummaryResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<LfgCardDetailResponse?>> GetDetailAsync(Guid cardId, Guid? currentUserId)
        {
            var summary = await _context.LfgCards.AsNoTracking().Where(c => c.Id == cardId && !c.IsDeleted).Select(ToSummary).FirstOrDefaultAsync();
            if (summary == null) return Fail<LfgCardDetailResponse?>(404, "Không tìm thấy kèo.");

            var extra = await _context.LfgCards.AsNoTracking().Where(c => c.Id == cardId)
                .Select(c => new { c.Booking.TotalAmount, c.CancelledAt, c.CancelReason, c.HostAbsorbedAt })
                .FirstAsync();

            var participants = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.LfgCardId == cardId && !p.IsDeleted && p.UserId != null)
                .OrderBy(p => p.JoinedAt)
                .Select(p => new LfgParticipantResponse
                {
                    UserId = p.UserId!.Value,
                    FullName = p.User!.FullName,
                    AvatarUrl = p.User.AvatarUrl,
                    FairPlayScore = p.User.FairPlayScore,
                    Status = p.Status.ToString(),
                    PaymentStatus = p.PaymentStatus.ToString(),
                    AmountPaid = p.AmountPaid,
                    SettledAt = p.SettledAt,
                    IsCheckedIn = p.IsCheckedIn,
                    JoinedAt = p.JoinedAt,
                    Side = p.Side,
                    InvitedById = p.InvitedById,
                    InvitedByName = _context.Accounts.Where(a => a.Id == p.InvitedById).Select(a => a.FullName).FirstOrDefault(),
                    PaidById = p.PaidById,
                    PaidByName = _context.Accounts.Where(a => a.Id == p.PaidById).Select(a => a.FullName).FirstOrDefault(),
                    InviteExpiresAt = p.InviteExpiresAt
                })
                .ToListAsync();

            bool isHost = currentUserId.HasValue && currentUserId.Value == summary.HostId;
            var detail = CopySummary<LfgCardDetailResponse>(summary);
            detail.BookingTotalAmount = extra.TotalAmount;
            detail.CancelledAt = extra.CancelledAt;
            detail.CancelReason = extra.CancelReason;
            detail.HostAbsorbedAt = extra.HostAbsorbedAt;
            detail.AcceptedCount = participants.Count(p => p.Status == nameof(LfgParticipantStatus.ACCEPTED));
            detail.PendingCount = participants.Count(p => p.Status == nameof(LfgParticipantStatus.PENDING));
            detail.InvitedCount = participants.Count(p => p.Status == nameof(LfgParticipantStatus.INVITED));
            if (summary.SideSize.HasValue)
            {
                bool Holds(LfgParticipantResponse p) => p.Status == nameof(LfgParticipantStatus.ACCEPTED) || p.Status == nameof(LfgParticipantStatus.INVITED);
                detail.RemainingSideA = Math.Max(0, summary.SideSize.Value - 1 - participants.Count(p => Holds(p) && p.Side == "A"));
                detail.RemainingSideB = Math.Max(0, summary.SideSize.Value - participants.Count(p => Holds(p) && p.Side == "B"));
            }
            detail.IsHost = isHost;
            detail.MyStatus = currentUserId.HasValue ? participants.FirstOrDefault(p => p.UserId == currentUserId.Value)?.Status : null;
            // Người ngoài thấy người đã vào kèo / đang được giữ chỗ; chủ kèo thấy cả người chờ duyệt / đã rời
            detail.Participants = isHost ? participants
                : participants.Where(p => p.Status == nameof(LfgParticipantStatus.ACCEPTED) || p.Status == nameof(LfgParticipantStatus.INVITED)
                    || (currentUserId.HasValue && p.UserId == currentUserId.Value)).ToList();

            return new ApiResponse<LfgCardDetailResponse?> { StatusCode = 200, Message = "Success", Data = detail };
        }

        public async Task<ApiResponse<IEnumerable<LfgCardSummaryResponse>>> GetMyCardsAsync(Guid hostId, string? status)
        {
            var (filter, error) = ParseCardStatus(status);
            if (error != null) return Fail<IEnumerable<LfgCardSummaryResponse>>(400, error);

            var query = _context.LfgCards.AsNoTracking().Where(c => c.HostId == hostId && !c.IsDeleted);
            if (filter.HasValue) query = query.Where(c => c.Status == filter.Value);

            var items = await query.OrderByDescending(c => c.Booking.CourtSlot.StartTime).Select(ToSummary).ToListAsync();
            return new ApiResponse<IEnumerable<LfgCardSummaryResponse>>
            {
                StatusCode = 200,
                Message = items.Count == 0 ? "Bạn chưa tạo kèo nào" : "Success",
                Data = items
            };
        }

        /// <param name="sort">play_time (mặc định: giờ chơi mới nhất trước) | joined (vừa tham gia trước) | created (kèo tạo mới nhất trước)</param>
        public async Task<ApiResponse<IEnumerable<LfgJoinedCardResponse>>> GetJoinedCardsAsync(Guid userId, string? status, string? sort = null)
        {
            LfgParticipantStatus? filter = null;
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<LfgParticipantStatus>(status.Trim(), true, out var parsed))
                    return Fail<IEnumerable<LfgJoinedCardResponse>>(400, "status chỉ nhận: PENDING, ACCEPTED, INVITED, DECLINED, REJECTED, LEFT, REMOVED, CANCELLED.");
                filter = parsed;
            }

            var rows = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.UserId == userId && !p.IsDeleted && !p.LfgCard.IsDeleted && (filter == null || p.Status == filter))
                .OrderByDescending(p => p.LfgCard.Booking.CourtSlot.StartTime)
                .Select(p => new { p.LfgCardId, p.Status, p.PaymentStatus, p.AmountPaid, p.SettledAt, p.IsCheckedIn, p.JoinedAt, p.LfgCard.CreatedAt })
                .ToListAsync();
            rows = (sort?.Trim().ToLowerInvariant()) switch
            {
                "joined" => rows.OrderByDescending(r => r.JoinedAt).ToList(),
                "created" => rows.OrderByDescending(r => r.CreatedAt).ToList(),
                _ => rows
            };

            var cardIds = rows.Select(r => r.LfgCardId).ToList();
            var cards = await _context.LfgCards.AsNoTracking().Where(c => cardIds.Contains(c.Id)).Select(ToSummary).ToListAsync();
            var cardMap = cards.ToDictionary(c => c.Id);

            var items = rows.Where(r => cardMap.ContainsKey(r.LfgCardId)).Select(r =>
            {
                var item = CopySummary<LfgJoinedCardResponse>(cardMap[r.LfgCardId]);
                item.MyStatus = r.Status.ToString();
                item.MyPaymentStatus = r.PaymentStatus.ToString();
                item.MyAmountPaid = r.AmountPaid;
                item.MySettledAt = r.SettledAt;
                item.MyIsCheckedIn = r.IsCheckedIn;
                item.MyJoinedAt = r.JoinedAt;
                return item;
            }).ToList();

            return new ApiResponse<IEnumerable<LfgJoinedCardResponse>>
            {
                StatusCode = 200,
                Message = items.Count == 0 ? "Bạn chưa tham gia kèo nào" : "Success",
                Data = items
            };
        }

        // =========================================================================
        // CHỦ KÈO: TẠO / SỬA / HỦY
        // =========================================================================

        public async Task<ApiResponse<LfgCardDetailResponse?>> CreateAsync(Guid hostId, CreateLfgRequest request)
        {
            var friendIds = (request.FriendIds ?? new List<Guid>()).Where(id => id != Guid.Empty).Distinct().ToList();
            if (friendIds.Contains(hostId)) return Fail<LfgCardDetailResponse?>(400, "Không thể tự thêm chính mình vào danh sách bạn bè đi cùng.");
            if (friendIds.Count > MaxFriends) return Fail<LfgCardDetailResponse?>(400, $"Chỉ được mang theo tối đa {MaxFriends} người.");
            var payMode = NormalizePayMode(request.FriendPayMode);
            if (payMode == null) return Fail<LfgCardDetailResponse?>(400, "friendPayMode chỉ nhận: SELF (mỗi người tự trả) hoặc PAYER (chủ kèo trả hộ).");

            // Kèo đội (Team vs Team): bắt buộc thể thức, không mang bạn lẻ; người chơi là thành viên 2 đội (vào kèo khi có đội nhận)
            bool teamCard = request.HostTeamId.HasValue;
            if (teamCard)
            {
                if (friendIds.Count > 0) return Fail<LfgCardDetailResponse?>(400, "Kèo đội không kèm bạn bè lẻ (friendIds): thành viên 2 đội tự vào kèo khi có đội nhận.");
                if (!request.SideSize.HasValue) return Fail<LfgCardDetailResponse?>(400, "Kèo đội cần sideSize (số người mỗi đội) đúng thể thức của môn.");
                if (request.RequireApproval) return Fail<LfgCardDetailResponse?>(400, "Kèo đội không hỗ trợ duyệt thành viên: đội nhận kèo vào ngay.");
            }

            int strangers = teamCard ? 0 : request.SlotsNeeded;
            if (request.SideSize.HasValue)
            {
                if (request.SideSize < 1 || request.SideSize > MaxSideSize)
                    return Fail<LfgCardDetailResponse?>(400, $"Số người mỗi bên phải từ 1 đến {MaxSideSize}.");
                if (1 + friendIds.Count > request.SideSize)
                    return Fail<LfgCardDetailResponse?>(400, $"Phe của bạn tối đa {request.SideSize} người (gồm bạn), nhưng bạn mang theo {friendIds.Count} người.");
                int expected = 2 * request.SideSize.Value - 1 - friendIds.Count;
                if (strangers != 0 && strangers != expected)
                    return Fail<LfgCardDetailResponse?>(400, $"Kèo {request.SideSize}v{request.SideSize} có {2 * request.SideSize} người: bạn và {friendIds.Count} người đi cùng, cần tìm thêm đúng {expected} người (hoặc bỏ trống slotsNeeded).");
                strangers = expected;
            }
            if (strangers < 1 && friendIds.Count == 0)
                return Fail<LfgCardDetailResponse?>(400, $"Số người cần tìm phải từ 1 đến {MaxSlots}.");
            if (strangers < 0 || strangers + friendIds.Count > MaxSlots)
                return Fail<LfgCardDetailResponse?>(400, $"Tổng số người tham gia (không tính chủ kèo) tối đa {MaxSlots}.");

            if (!string.IsNullOrWhiteSpace(request.SkillLevelTag) && !UserProfileService.SkillLevels.Contains(request.SkillLevelTag.Trim().ToUpperInvariant()))
                return Fail<LfgCardDetailResponse?>(400, $"Trình độ kèo chỉ nhận: {string.Join(", ", UserProfileService.SkillLevels)}.");

            // Chỉ người chơi mới tạo kèo (chủ sân / admin không tạo kèo, kể cả trên sân của mình)
            var hostRole = await _context.Accounts.AsNoTracking().Where(a => a.Id == hostId).Select(a => (Guid?)a.RoleId).FirstOrDefaultAsync();
            if (hostRole != RoleIds.Player) return Fail<LfgCardDetailResponse?>(403, "Chỉ tài khoản người chơi mới tạo được kèo.");

            // Điểm Fair Play dưới mức tối thiểu / bị cấm thì không được tạo kèo
            var hostBlock = await FairPlayRules.GetClaimBlockReasonAsync(_context, hostId);
            if (hostBlock != null) return Fail<LfgCardDetailResponse?>(403, hostBlock);
            if (await OnboardingRules.IsMissingAsync(_context, hostId)) return Fail<LfgCardDetailResponse?>(403, OnboardingRules.NotCompletedMessage).WithError(ErrorCodes.OnboardingRequired);

            var friendError = await ValidateFriendsAsync(friendIds);
            if (friendError != null) return Fail<LfgCardDetailResponse?>(400, friendError);

            var slot = await _context.CourtSlots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.CourtSlotId);
            if (slot == null) return Fail<LfgCardDetailResponse?>(404, "Không tìm thấy ca sân.");
            var capError = await MaxLfgPlayersErrorAsync(slot.CourtId, 1 + friendIds.Count + strangers);
            if (capError != null) return Fail<LfgCardDetailResponse?>(400, capError);

            // Kèo đối kháng Team vs Team: số người mỗi đội theo môn (SportTeamFormats.AllowedTeamSizes) và đúng thể thức sân
            if (request.SideSize.HasValue)
            {
                var court = await _context.Courts.AsNoTracking().Where(c => c.Id == slot.CourtId)
                    .Select(c => new { c.TeamSize, c.CategoryId, SportName = c.Category.Name, c.Category.ScoringRule, c.Category.SportType }).FirstAsync();
                var sizes = await SportTeamFormats.FormatSizesAsync(_context, court.CategoryId);
                var formatError = SportTeamFormats.Validate(request.SideSize.Value, court.ScoringRule, court.SportName, court.SportType, sizes.GetValueOrDefault(court.CategoryId));
                if (formatError != null) return Fail<LfgCardDetailResponse?>(400, formatError);
                if (court.TeamSize.HasValue && court.TeamSize != request.SideSize)
                    return Fail<LfgCardDetailResponse?>(400, $"Sân này là sân {court.TeamSize} người mỗi đội, không tổ chức được kèo {request.SideSize}v{request.SideSize}.");
                if (teamCard)
                {
                    var (_, teamError, teamCode) = await TeamLineupAsync(request.HostTeamId!.Value, hostId, request.SideSize.Value, court.CategoryId);
                    if (teamError != null) return Fail<LfgCardDetailResponse?>(teamCode, teamError);
                }
            }
            // Kèo phải gom đủ người trước giờ chơi 2 ngày (quá hạn mà chưa đủ thì tự hủy kèo và đơn sân, hoàn 100%)
            if (slot.StartTime <= DateTimeOffset.UtcNow + BookingSettlementService.LfgFillDeadline)
                return Fail<LfgCardDetailResponse?>(400, $"Kèo phải được tạo trước giờ chơi ít nhất {LfgRules.LockLabel} để kịp gom người.");

            int numberOfSlots = request.NumberOfSlots <= 0 ? 1 : request.NumberOfSlots;
            if (numberOfSlots > MaxLfgCourtSlots) return Fail<LfgCardDetailResponse?>(400, $"Số ca liên tiếp phải từ 1 đến {MaxLfgCourtSlots}.");

            // Chủ kèo / bạn đi cùng đã có lịch chơi khác trùng khung giờ (đơn sân hoặc kèo khác) thì không tạo được
            var playEnd = numberOfSlots == 1 ? slot.EndTime
                : await _context.CourtSlots.AsNoTracking()
                    .Where(s => s.CourtId == slot.CourtId && !s.IsDeleted && s.StartTime >= slot.StartTime)
                    .OrderBy(s => s.StartTime).Take(numberOfSlots).MaxAsync(s => (DateTimeOffset?)s.EndTime) ?? slot.EndTime;
            var busy = await BusyUsersAsync(friendIds.Append(hostId).ToList(), slot.StartTime, playEnd);
            var timeRange = $"{VietnamTime.Format(slot.StartTime, "HH:mm")} - {VietnamTime.Format(playEnd, "HH:mm")} ngày {VietnamTime.Format(slot.StartTime, "dd/MM/yyyy")}";
            if (busy.Contains(hostId))
                return Fail<LfgCardDetailResponse?>(409, $"Bạn đã có lịch chơi khác (đơn đặt sân hoặc kèo) trùng khung giờ {timeRange}.");
            if (busy.Count > 0)
                return Fail<LfgCardDetailResponse?>(409, $"{string.Join(", ", await NamesAsync(busy))} đã có lịch chơi khác trùng khung giờ {timeRange}, không thể đi cùng.");

            // Đặt sân (trừ 100% tiền sân từ ví chủ kèo) bằng luồng đặt sân chuẩn. Nhiều ca liên tiếp được gộp thành 1 ca dài, 1 đơn
            // ngay trong transaction khóa ca của luồng đặt sân (không có khoảng hở để người khác đặt chen ca vừa gộp)
            var bookingRes = await _bookingService.CreateBookingAsync(hostId, new CreateBookingRequest { CourtSlotId = slot.Id, NumberOfSlots = numberOfSlots });
            if (bookingRes.StatusCode != 201)
            {
                // Luồng đặt sân đã rollback DB; bỏ các thay đổi còn lưu trong bộ nhớ (ca đã gộp tạm)
                _context.ChangeTracker.Clear();
                return Fail<LfgCardDetailResponse?>(bookingRes.StatusCode, bookingRes.Message).WithError(bookingRes.ErrorCode!, bookingRes.ErrorDetail);
            }

            var bookingId = (Guid)bookingRes.Data!.GetType().GetProperty("id")!.GetValue(bookingRes.Data)!;
            decimal courtPrice = await _context.Bookings.AsNoTracking().Where(b => b.Id == bookingId).Select(b => b.TotalAmount).FirstAsync();

            // Phần mỗi người = tiền sân chia đều cho tất cả người chơi (chủ kèo + bạn mang theo + người cần tìm), làm tròn xuống.
            // Chủ kèo không tự đặt giá (vd ghép 4 người: mỗi người 1/4, ghép 2 người: 1/2)
            int totalPlayers = 1 + friendIds.Count + strangers;
            decimal price = Math.Floor(courtPrice / totalPlayers);
            var now = DateTimeOffset.UtcNow;

            // Đơn sân đã commit ở bước trên: lưu kèo lỗi thì hủy đơn và hoàn 100% tiền sân, không để chủ kèo mất tiền mà không có kèo
            var card = new LfgCard
            {
                Id = Guid.NewGuid(),
                HostId = hostId,
                BookingId = bookingId,
                HostTeamId = request.HostTeamId,
                TotalSlots = strangers + friendIds.Count,
                SlotsNeeded = strangers,
                SideSize = request.SideSize,
                PricePerPerson = price,
                SkillLevelTag = string.IsNullOrWhiteSpace(request.SkillLevelTag) ? null : request.SkillLevelTag.Trim().ToUpperInvariant(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                RequireApproval = request.RequireApproval,
                Status = strangers == 0 ? LfgCardStatus.FILLED : LfgCardStatus.PENDING,
                CreatedAt = now
            };

            // Bạn bè của chủ kèo: phe A. PAYER = chủ kèo đã trả cả tiền sân nên không thu thêm; SELF = giữ chỗ chờ tự trả
            var expires = InviteExpiry(now, slot.StartTime);
            try
            {
                _context.LfgCards.Add(card);
                foreach (var fid in friendIds)
                {
                    var p = NewFriendRow(card.Id, fid, hostId, request.SideSize.HasValue ? "A" : null, now);
                    if (payMode == PayModePayer) MarkPaidBy(p, card, fid, hostId);
                    else { p.Status = LfgParticipantStatus.INVITED; p.InviteExpiresAt = expires; }
                    _context.LfgParticipants.Add(p);
                }
                var place = await _context.Courts.AsNoTracking().Where(c => c.Id == slot.CourtId).Select(c => new { c.CategoryId, c.FacilityId }).FirstAsync();
                ActivityLog.Add(_context, hostId, ActivityLog.CreateLfg, place.CategoryId, place.FacilityId, card.Id, slot.StartTime);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Create LFG card failed after booking {BookingId} was paid, refunding the booking", bookingId);
                _context.ChangeTracker.Clear();
                return await RefundFailedCreateAsync(bookingId)
                    ? Fail<LfgCardDetailResponse?>(500, "Tạo kèo thất bại do lỗi hệ thống. Đơn đặt sân vừa tạo đã được hủy và hoàn 100% tiền sân vào ví, vui lòng thử lại.")
                    : Fail<LfgCardDetailResponse?>(500, "Tạo kèo thất bại do lỗi hệ thống và chưa hoàn được tiền sân tự động. Vui lòng liên hệ hỗ trợ để được hoàn tiền.");
            }

            var hostName = await _context.Accounts.Where(a => a.Id == hostId).Select(a => a.FullName).FirstOrDefaultAsync();
            await NotifyFriendsAsync(friendIds, payMode, hostName, card, price, expires);
            // Không phát kèo cho toàn hệ thống: chỉ báo những người phù hợp nhất theo khảo sát + hành vi (kèo đội chờ 1 đội nhận, không ghép lẻ)
            if (card.SlotsNeeded > 0 && !teamCard) await NotifyMatchingPlayersAsync(card.Id, friendIds.Append(hostId));

            var res = await GetDetailAsync(card.Id, hostId);
            res.StatusCode = 201;
            if (teamCard)
            {
                res.Message = $"Tạo kèo đội {request.SideSize}v{request.SideSize} thành công. Đã thanh toán tiền sân {courtPrice:N0} Điểm. Khi có 1 đội {request.SideSize} người nhận kèo, "
                    + $"đội trưởng đội nhận trả {price * request.SideSize.Value:N0} Điểm cho cả đội ({price:N0} Điểm/người); thành viên đội bạn không phải trả thêm. Kèo cần có đội nhận trước {VietnamTime.Format(slot.StartTime - LfgRules.LockBefore)}, nếu không sẽ tự hủy và hoàn tiền.";
                return res;
            }
            res.Message = $"Tạo kèo thành công. Đã thanh toán tiền sân {courtPrice:N0} Điểm; mỗi người tham gia trả {price:N0} Điểm. Kèo cần đủ người trước {VietnamTime.Format(slot.StartTime - LfgRules.LockBefore)}, nếu không sẽ tự hủy và hoàn tiền."
                + (friendIds.Count == 0 ? "" : payMode == PayModePayer
                    ? $" Bạn trả hộ {friendIds.Count} người đi cùng (tự thanh toán với nhau bên ngoài)."
                    : $" Đã gửi lời mời cho {friendIds.Count} người đi cùng, mỗi người cần xác nhận và trả {price:N0} Điểm trước {VietnamTime.Format(expires)}.");
            return res;
        }

        public async Task<ApiResponse<LfgCardDetailResponse?>> UpdateAsync(Guid hostId, Guid cardId, UpdateLfgRequest request)
        {
            var card = await _context.LfgCards.Include(c => c.Booking).ThenInclude(b => b.CourtSlot)
                .FirstOrDefaultAsync(c => c.Id == cardId && !c.IsDeleted);
            if (card == null) return Fail<LfgCardDetailResponse?>(404, "Không tìm thấy kèo.");
            if (card.HostId != hostId) return Fail<LfgCardDetailResponse?>(403, "Chỉ chủ kèo mới có quyền sửa kèo.");
            if (card.Status == LfgCardStatus.CANCELLED) return Fail<LfgCardDetailResponse?>(400, "Kèo đã bị hủy.");
            if (card.Booking.CourtSlot.StartTime <= DateTimeOffset.UtcNow) return Fail<LfgCardDetailResponse?>(400, "Kèo đã tới giờ chơi, không thể sửa.");
            if (request.TotalSlots == null && request.SkillLevelTag == null && request.Description == null)
                return Fail<LfgCardDetailResponse?>(400, "Vui lòng nhập thông tin cần sửa.");

            if (request.TotalSlots.HasValue)
            {
                if (card.SideSize.HasValue)
                    return Fail<LfgCardDetailResponse?>(400, $"Kèo đối kháng {card.SideSize}v{card.SideSize} có số người cố định, không thể đổi tổng số suất.");
                if (LfgRules.IsLocked(card.Booking.CourtSlot.StartTime, DateTimeOffset.UtcNow))
                    return Fail<LfgCardDetailResponse?>(400, "Kèo đã chốt, không thể đổi số người.");
                // Phần tiền mỗi người phụ thuộc tổng số người nên chỉ đổi được khi chưa có ai vào kèo / được giữ chỗ
                int reserved = await CountReservedAsync(cardId);
                if (reserved > 0)
                    return Fail<LfgCardDetailResponse?>(400, $"Kèo đã có {reserved} người tham gia / được giữ chỗ, không thể đổi tổng số người.");

                var capError = await MaxLfgPlayersErrorAsync(card.Booking.CourtSlot.CourtId, 1 + request.TotalSlots.Value);
                if (capError != null) return Fail<LfgCardDetailResponse?>(400, capError);
                card.TotalSlots = request.TotalSlots.Value;
                card.SlotsNeeded = card.TotalSlots;
                card.PricePerPerson = Math.Floor(card.Booking.TotalAmount / (1 + card.TotalSlots));
                card.Status = LfgCardStatus.PENDING;
            }
            if (request.SkillLevelTag != null)
            {
                var tag = request.SkillLevelTag.Trim().ToUpperInvariant();
                if (tag.Length > 0 && !UserProfileService.SkillLevels.Contains(tag))
                    return Fail<LfgCardDetailResponse?>(400, $"Trình độ kèo chỉ nhận: {string.Join(", ", UserProfileService.SkillLevels)}.");
                card.SkillLevelTag = tag.Length == 0 ? null : tag;
            }
            if (request.Description != null) card.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            await _context.SaveChangesAsync();

            var res = await GetDetailAsync(cardId, hostId);
            res.Message = "Cập nhật kèo thành công.";
            return res;
        }

        public async Task<ApiResponse<object?>> CancelAsync(Guid hostId, Guid cardId, CancelLfgRequest? request)
        {
            if (request?.Reason != null && LfgRules.ValidateReason(request.Reason) is string reasonError) return Fail<object?>(400, reasonError);
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.HostId != hostId) return Fail<object?>(403, "Chỉ chủ kèo mới có quyền hủy kèo.");
                if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy trước đó.");

                var booking = await _context.Bookings.Include(b => b.CourtSlot).Include(b => b.Participants).FirstAsync(b => b.Id == card.BookingId);
                var now = DateTimeOffset.UtcNow;
                if (booking.Status == BookingStatus.CHECKED_IN || booking.CourtSlot.StartTime <= now)
                    return Fail<object?>(400, "Kèo đã tới giờ chơi hoặc đã check-in, không thể hủy.");
                // Hủy kèo: người tham gia được hoàn 100% và nhận mã giảm 5% (đặt ca lẻ). Tiền sân của chủ kèo hoàn theo bậc thang như hủy đơn đặt sân
                // (từ 7 ngày 100%, từ 3 ngày 80%, từ 48 giờ 50%, dưới 48 giờ 0%); phần không hoàn chuyển cho chủ sân (nền tảng thu % trên giá gốc của ca).
                // Chủ kèo bị trừ điểm Fair Play
                var joinerIds = await _context.LfgParticipants.Where(p => p.LfgCardId == cardId && !p.IsDeleted && p.UserId != null && p.UserId != hostId
                    && p.Status == LfgParticipantStatus.ACCEPTED).Select(p => p.UserId!.Value).Distinct().ToListAsync();
                var (_, refundPercent, policyTier) = BookingCancelPolicy.Evaluate(booking.CourtSlot.StartTime - now, false, false);

                var reason = string.IsNullOrWhiteSpace(request?.Reason) ? "Chủ kèo hủy kèo" : request!.Reason!.Trim();
                var result = await LfgCancellationHelper.CancelAsync(_context, _walletRepo, _logger, card, reason);
                decimal hostRefund = await CancelBookingAsync(booking, $"Hủy kèo LFG: {reason}", refundPercent > 0 ? "LFG_HOST_CANCEL" : "NO_REFUND_LATE_CANCEL", refundPercent);
                var voucherPercent = await VoucherService.IssueLfgHostCancelVouchersAsync(_context, booking.Id, joinerIds);
                var penalty = await FairPlayRules.ApplyAsync(_context, hostId, FairPlayRules.HostCancelPenalty, FairPlayRules.SourceCancel, $"Chủ kèo tự hủy kèo: {reason}", cardId);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                if (result != null) await LfgCancellationHelper.NotifyAsync(_notificationService, _logger, result, "Chủ kèo", reason, bookingCancelled: false);
                foreach (var id in joinerIds)
                    await NotifySafelyAsync(id, "Nhận mã giảm giá do chủ kèo hủy kèo",
                        $"Chủ kèo đã hủy kèo. Bạn được hoàn 100% tiền của mình và nhận mã giảm {voucherPercent}% (đặt 1 ca lẻ) trong ví.", NotificationReferenceTypes.LfgCard, cardId);
                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đã hủy kèo. Hoàn {result?.TotalRefunded ?? 0:N0} Điểm cho {result?.RefundedCount ?? 0} người tham gia; tiền sân được hoàn {refundPercent:0.##}% ({hostRefund:N0} Điểm) theo chính sách hủy."
                        + (penalty != 0 ? $" Bạn bị trừ {Math.Abs(penalty):0.##} điểm Fair Play vì tự hủy kèo." : ""),
                    Data = new
                    {
                        lfgCardId = card.Id, refundedParticipants = result?.RefundedCount ?? 0, totalRefundedToParticipants = result?.TotalRefunded ?? 0,
                        hostRefund, refundPercent, policyTier, vouchersIssued = joinerIds.Count, fairPlayPenalty = penalty
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Cancel LFG {CardId} failed", cardId);
                return Fail<object?>(500, "Hủy kèo thất bại, vui lòng thử lại sau.");
            }
        }

        /// <summary>
        /// Chủ kèo chốt kèo sớm khi còn thiếu người (chỉ trước mốc chốt): tự gánh phần tiền các suất trống (không thu thêm của ai),
        /// giữ nguyên người đã vào / đang được giữ chỗ, từ chối các yêu cầu đang chờ duyệt, đóng nhận suất mới.
        /// Kèo chuyển FILLED nên không bị hủy (và phạt 50% tiền sân) ở mốc chốt
        /// </summary>
        public async Task<ApiResponse<object?>> ConfirmAbsorbAsync(Guid hostId, Guid cardId)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.HostId != hostId) return Fail<object?>(403, "Chỉ chủ kèo mới có quyền chốt kèo.");
                if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy.");
                if (card.HostAbsorbedAt != null) return Fail<object?>(400, "Kèo đã được chốt sớm trước đó.");
                if (card.HostTeamId != null) return Fail<object?>(400, "Kèo đội phải chờ đội thách đấu nhận kèo, không thể tự gánh suất trống.");
                if (card.Status == LfgCardStatus.FILLED || card.SlotsNeeded <= 0) return Fail<object?>(400, "Kèo đã đủ người, không cần chốt sớm.");

                var booking = await _context.Bookings.Include(b => b.CourtSlot).FirstAsync(b => b.Id == card.BookingId);
                var now = DateTimeOffset.UtcNow;
                if (booking.Status == BookingStatus.CANCELLED) return Fail<object?>(400, "Đặt sân của kèo đã bị hủy.");
                if (LfgRules.IsLocked(booking.CourtSlot.StartTime, now))
                    return Fail<object?>(400, $"Đã qua mốc chốt kèo ({LfgRules.LockLabel} trước giờ chơi), không thể chốt sớm.");

                int absorbed = card.SlotsNeeded;
                card.HostAbsorbedAt = now;
                card.SlotsNeeded = 0;
                card.Status = LfgCardStatus.FILLED;

                // Yêu cầu đang chờ duyệt chưa trả tiền nên chỉ cần từ chối
                var pending = await _context.LfgParticipants
                    .Where(p => p.LfgCardId == cardId && !p.IsDeleted && p.Status == LfgParticipantStatus.PENDING).ToListAsync();
                foreach (var p in pending)
                {
                    p.Status = LfgParticipantStatus.REJECTED;
                    p.RespondedAt = now;
                }
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                foreach (var id in pending.Where(p => p.UserId.HasValue && p.InvitedById == null).Select(p => p.UserId!.Value).Distinct())
                    await NotifySafelyAsync(id, "Yêu cầu vào kèo bị từ chối", "Chủ kèo đã chốt kèo sớm nên không nhận thêm người.", NotificationReferenceTypes.LfgCard, cardId);
                var joiners = await _context.LfgParticipants.AsNoTracking()
                    .Where(p => p.LfgCardId == cardId && !p.IsDeleted && p.UserId != null && p.UserId != hostId && p.Status == LfgParticipantStatus.ACCEPTED)
                    .Select(p => p.UserId!.Value).Distinct().ToListAsync();
                foreach (var id in joiners)
                    await NotifySafelyAsync(id, "Kèo đã được chốt", $"Chủ kèo đã chốt kèo lúc {VietnamTime.Format(booking.CourtSlot.StartTime)} và tự gánh các suất còn trống. Hẹn gặp bạn ở sân!",
                        NotificationReferenceTypes.LfgCard, cardId);

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đã chốt kèo. Bạn tự gánh {absorbed} suất còn trống (khoảng {absorbed * card.PricePerPerson:N0} Điểm không thu được), kèo không nhận thêm người và sẽ không bị hủy ở mốc chốt.",
                    Data = new { lfgCardId = card.Id, status = card.Status.ToString(), absorbedSlots = absorbed, absorbedAmount = absorbed * card.PricePerPerson, hostAbsorbedAt = card.HostAbsorbedAt, rejectedRequests = pending.Count }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Confirm absorb LFG {CardId} failed", cardId);
                return Fail<object?>(500, "Chốt kèo thất bại, vui lòng thử lại sau.");
            }
        }

        /// <summary>Lưu kèo lỗi sau khi đơn sân đã trả tiền: hủy đơn và hoàn 100% tiền sân cho chủ kèo. false = chưa hoàn được (đã ghi log)</summary>
        private async Task<bool> RefundFailedCreateAsync(Guid bookingId)
        {
            try
            {
                await using var tx = await _context.Database.BeginTransactionAsync();
                var booking = await _context.Bookings.Include(b => b.CourtSlot).FirstAsync(b => b.Id == bookingId);
                await CancelBookingWithFullRefundAsync(booking, "Tạo kèo LFG thất bại do lỗi hệ thống", "LFG_CREATE_FAILED");
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogCritical(ex, "Refund booking {BookingId} after failed LFG create failed", bookingId);
                _context.ChangeTracker.Clear();
                return false;
            }
        }

        /// <summary>
        /// Những người đã có lịch chơi trùng khung giờ [start, end): là người đặt / người góp tiền của đơn sân chưa hủy,
        /// hoặc đang trong kèo chưa hủy (đã vào, đang chờ duyệt, đang được giữ chỗ)
        /// </summary>
        private async Task<List<Guid>> BusyUsersAsync(List<Guid> userIds, DateTimeOffset start, DateTimeOffset end)
        {
            var hosts = await _context.Bookings.AsNoTracking()
                .Where(b => userIds.Contains(b.HostId) && !b.IsDeleted && b.Status != BookingStatus.CANCELLED
                    && b.CourtSlot.StartTime < end && b.CourtSlot.EndTime > start)
                .Select(b => b.HostId).ToListAsync();
            var payers = await _context.BookingParticipants.AsNoTracking()
                .Where(p => userIds.Contains(p.UserId) && !p.IsDeleted && !p.Booking.IsDeleted && p.Booking.Status != BookingStatus.CANCELLED
                    && p.PaymentStatus != PaymentStatus.REFUNDED
                    // Đơn sân của kèo: người chơi trong kèo xét theo LfgParticipants (rời kèo thì không còn bận)
                    && !_context.LfgCards.Any(c => c.BookingId == p.BookingId)
                    && p.Booking.CourtSlot.StartTime < end && p.Booking.CourtSlot.EndTime > start)
                .Select(p => p.UserId).ToListAsync();
            var players = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.UserId != null && userIds.Contains(p.UserId.Value) && !p.IsDeleted
                    && (p.Status == LfgParticipantStatus.ACCEPTED || p.Status == LfgParticipantStatus.PENDING || p.Status == LfgParticipantStatus.INVITED)
                    && !p.LfgCard.IsDeleted && p.LfgCard.Status != LfgCardStatus.CANCELLED
                    && p.LfgCard.Booking.CourtSlot.StartTime < end && p.LfgCard.Booking.CourtSlot.EndTime > start)
                .Select(p => p.UserId!.Value).ToListAsync();
            return hosts.Concat(payers).Concat(players).Distinct().ToList();
        }

        /// <summary>Hủy đơn sân của kèo và hoàn 100% tiền sân (cùng transaction của luồng gọi)</summary>
        private Task<decimal> CancelBookingWithFullRefundAsync(Booking booking, string reason, string refundStatus) =>
            CancelBookingAsync(booking, reason, refundStatus, 100m);

        /// <summary>
        /// Hủy đơn sân của kèo, hoàn refundPercent% tiền sân; phần còn lại chuyển cho chủ sân qua BookingPayoutHelper
        /// (người nhận suất đã gắn vào đơn vẫn được hoàn đủ). Cùng transaction của luồng gọi
        /// </summary>
        private async Task<decimal> CancelBookingAsync(Booking booking, string reason, string refundStatus, decimal refundPercent)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {booking.Id} FOR UPDATE");
            if (booking.Status == BookingStatus.CANCELLED) return 0;
            decimal amount = Math.Round(booking.TotalAmount * refundPercent / 100m, 0);
            var refund = await BookingPayoutHelper.RefundAsync(_context, _walletRepo, _configuration, booking, amount, refundStatus, refundPercent: refundPercent);
            _context.BookingCancellations.Add(new BookingCancellation
            {
                Id = Guid.NewGuid(), BookingId = booking.Id, CancelledBy = booking.HostId, Reason = reason.Length > 500 ? reason[..500] : reason,
                RefundAmount = refund, PenaltyAmount = Math.Max(0, booking.TotalAmount - refund)
            });
            booking.Status = BookingStatus.CANCELLED;
            if (booking.CourtSlot.Status is CourtSlotStatus.Booked or CourtSlotStatus.Locking)
                await BookingSlotRelease.ReleaseAsync(_context, booking, CourtSlotStatus.Available);
            return refund;
        }

        // =========================================================================
        // LÝ DO HỦY CÓ SẴN
        // =========================================================================

        public ApiResponse<IReadOnlyList<string>> GetCancelReasons() =>
            new() { StatusCode = 200, Message = "Success", Data = LfgRules.CancelReasons };

        // =========================================================================
        // NGƯỜI CHƠI: NHẬN SUẤT / RỜI KÈO / VÉ QR
        // =========================================================================

        public async Task<ApiResponse<object?>> ClaimSlotAsync(Guid userId, Guid cardId, ClaimLfgRequest? request = null)
        {
            if (request?.ChallengerTeamId != null) return await ClaimAsTeamAsync(userId, cardId, request.ChallengerTeamId.Value);
            var friendIds = (request?.FriendIds ?? new List<Guid>()).Where(id => id != Guid.Empty && id != userId).Distinct().ToList();
            if (friendIds.Count > MaxFriends) return Fail<object?>(400, $"Chỉ được kéo theo tối đa {MaxFriends} người.");
            var payMode = NormalizePayMode(request?.FriendPayMode);
            if (payMode == null) return Fail<object?>(400, "friendPayMode chỉ nhận: SELF (mỗi người tự trả) hoặc PAYER (bạn trả hộ).");
            string? side = null;
            // ANY = không chọn phe, để hệ thống tự xếp
            if (!string.IsNullOrWhiteSpace(request?.Side) && !request!.Side!.Trim().Equals("ANY", StringComparison.OrdinalIgnoreCase))
            {
                side = request!.Side!.Trim().ToUpperInvariant();
                if (side is not ("A" or "B")) return Fail<object?>(400, "side chỉ nhận A (cùng phe chủ kèo) hoặc B (đối thủ).");
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Khóa dòng kèo để tránh 2 người cùng nhận suất cuối
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.HostTeamId != null) return Fail<object?>(400, "Đây là kèo đội: đội trưởng nhận kèo thay cả đội bằng challengerTeamId.");
                if (card.HostId == userId) return Fail<object?>(400, "Bạn là chủ kèo, không thể tự nhận suất.");
                if (friendIds.Contains(card.HostId)) return Fail<object?>(400, "Chủ kèo đã có trong kèo, không thể kéo theo.");
                if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy.");
                if (card.Status == LfgCardStatus.FILLED || card.SlotsNeeded <= 0) return Fail<object?>(400, "Kèo đã đủ người.");
                int groupSize = 1 + friendIds.Count;
                if (card.SlotsNeeded < groupSize)
                    return Fail<object?>(400, $"Kèo chỉ còn {card.SlotsNeeded} suất, không đủ cho nhóm {groupSize} người.");

                var booking = await _context.Bookings.Include(b => b.CourtSlot).ThenInclude(s => s.Court).FirstAsync(b => b.Id == card.BookingId);
                if (booking.Status == BookingStatus.CANCELLED) return Fail<object?>(400, "Đặt sân của kèo đã bị hủy.");
                if (booking.CourtSlot.StartTime <= DateTimeOffset.UtcNow) return Fail<object?>(400, "Kèo đã tới giờ chơi, không thể tham gia.");
                if (await FacilityUnavailableAsync(booking.CourtSlot.CourtId)) return Fail<object?>(400, FacilityUnavailableMessage);

                var userActive = await _context.Accounts.AnyAsync(a => a.Id == userId && a.IsActive && !a.IsDeleted);
                if (!userActive) return Fail<object?>(403, "Tài khoản của bạn đang bị khóa.");
                var claimBlock = await FairPlayRules.GetClaimBlockReasonAsync(_context, userId);
                if (claimBlock != null) return Fail<object?>(403, claimBlock);
                if (await OnboardingRules.IsMissingAsync(_context, userId)) return Fail<object?>(403, OnboardingRules.NotCompletedMessage).WithError(ErrorCodes.OnboardingRequired);
                var friendError = await ValidateFriendsAsync(friendIds);
                if (friendError != null) return Fail<object?>(400, friendError);
                var eloError = await EloGapErrorAsync(card.HostId, userId, friendIds, booking.CourtSlot.Court.CategoryId);
                if (eloError != null) return Fail<object?>(400, eloError);

                // Phe: kèo đối kháng thì cả nhóm vào cùng một phe còn đủ chỗ
                if (card.SideSize.HasValue)
                {
                    var (roomA, roomB) = await SideRoomAsync(card);
                    side ??= roomB >= roomA ? "B" : "A";
                    int room = side == "A" ? roomA : roomB;
                    if (room < groupSize)
                        return Fail<object?>(400, $"Phe {side} chỉ còn {room} chỗ, không đủ cho nhóm {groupSize} người." + (side == "A" ? $" Phe B còn {roomB} chỗ." : $" Phe A còn {roomA} chỗ."));
                }
                else side = null;

                var groupIds = friendIds.Prepend(userId).ToList();
                var existingRows = await _context.LfgParticipants.Where(p => p.LfgCardId == cardId && p.UserId != null && groupIds.Contains(p.UserId.Value) && !p.IsDeleted).ToListAsync();
                foreach (var e in existingRows)
                {
                    bool self = e.UserId == userId;
                    string who = self ? "Bạn" : $"Người đi cùng ({await NameAsync(e.UserId!.Value)})";
                    if (e.Status == LfgParticipantStatus.ACCEPTED) return Fail<object?>(409, $"{who} đã tham gia kèo này.");
                    if (e.Status == LfgParticipantStatus.PENDING) return Fail<object?>(409, self ? "Bạn đã gửi yêu cầu tham gia, vui lòng chờ chủ kèo duyệt." : $"{who} đang chờ duyệt vào kèo này.");
                    if (e.Status == LfgParticipantStatus.INVITED) return Fail<object?>(409, self ? "Bạn đang được mời vào kèo này, hãy xác nhận lời mời." : $"{who} đang được giữ chỗ trong kèo này.");
                    if (e.Status == LfgParticipantStatus.REMOVED) return Fail<object?>(403, self ? "Bạn đã bị chủ kèo loại khỏi kèo này." : $"{who} đã bị chủ kèo loại khỏi kèo này.");
                }

                var now = DateTimeOffset.UtcNow;
                var participant = Reuse(existingRows, cardId, userId, now);
                participant.Side = side;
                participant.InvitedById = null;
                participant.PaidById = null;
                participant.InviteExpiresAt = null;
                var friendRows = friendIds.Select(fid =>
                {
                    var p = Reuse(existingRows, cardId, fid, now);
                    p.Side = side;
                    p.InvitedById = userId;
                    p.PaidById = payMode == PayModePayer ? userId : null;
                    p.InviteExpiresAt = null;
                    return p;
                }).ToList();

                string message;
                var expires = InviteExpiry(now, booking.CourtSlot.StartTime);
                if (card.RequireApproval)
                {
                    participant.Status = LfgParticipantStatus.PENDING;
                    foreach (var f in friendRows) f.Status = LfgParticipantStatus.PENDING;
                    message = friendIds.Count == 0
                        ? "Đã gửi yêu cầu tham gia, vui lòng chờ chủ kèo duyệt. Tiền chỉ bị tạm giữ khi được duyệt."
                        : $"Đã gửi yêu cầu tham gia cho nhóm {groupSize} người, vui lòng chờ chủ kèo duyệt. Tiền chỉ bị tạm giữ khi được duyệt.";
                }
                else
                {
                    var payError = await AdmitGroupAsync(card, participant, friendRows, payMode, expires);
                    if (payError != null)
                    {
                        await tx.RollbackAsync();
                        return payError.ToResponse<object?>();
                    }
                    message = BuildJoinMessage(card, friendRows.Count, payMode, expires);
                    ActivityLog.Add(_context, userId, ActivityLog.ClaimLfg, booking.CourtSlot.Court.CategoryId, booking.CourtSlot.Court.FacilityId, card.Id, booking.CourtSlot.StartTime);
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var userName = await NameAsync(userId);
                await NotifySafelyAsync(card.HostId,
                    card.RequireApproval ? "Có người xin vào kèo" : "Có người vào kèo",
                    (card.RequireApproval ? $"{userName} muốn tham gia kèo của bạn" : $"{userName} đã tham gia kèo của bạn")
                        + (friendIds.Count > 0 ? $" cùng {friendIds.Count} người" : "") + (side != null ? $" (phe {side})" : "")
                        + (card.RequireApproval ? ", vui lòng duyệt." : "."), NotificationReferenceTypes.LfgCard, cardId);
                if (!card.RequireApproval) await NotifyFriendsAsync(friendIds, payMode, userName, card, card.PricePerPerson, expires);
                if (card.Status == LfgCardStatus.FILLED) await NotifyFilledAsync(card, booking.CourtSlot.StartTime);
                await SendLfgTicketEmailsAsync(cardId, friendIds.Append(userId));

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = message,
                    Data = new
                    {
                        lfgCardId = card.Id, status = participant.Status.ToString(), amountPaid = participant.AmountPaid, side,
                        groupSize, friendPayMode = friendIds.Count > 0 ? payMode : null, remainingSlots = card.SlotsNeeded
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Claim LFG {CardId} failed", cardId);
                return Fail<object?>(500, "Tham gia kèo thất bại, vui lòng thử lại sau.");
            }
        }

        /// <summary>Người nhận suất và từng bạn kéo theo phải có Elo cá nhân (môn của sân) chênh không quá ±LfgMaxGap so với chủ kèo</summary>
        private async Task<string?> EloGapErrorAsync(Guid hostId, Guid userId, List<Guid> friendIds, Guid sportId)
        {
            var (hostElo, _) = await SportRatingHelper.PersonalAsync(_context, hostId, sportId);
            foreach (var id in friendIds.Prepend(userId))
            {
                var (elo, _) = await SportRatingHelper.PersonalAsync(_context, id, sportId);
                int gap = Math.Abs(elo - hostElo);
                if (gap <= EloRules.LfgMaxGap) continue;
                string who = id == userId ? "Elo của bạn" : $"Elo của người đi cùng {await NameAsync(id)}";
                return $"{who} ({elo}) chênh {gap} so với chủ kèo ({hostElo}), vượt mức cho phép ±{EloRules.LfgMaxGap}.";
            }
            return null;
        }

        /// <summary>Số người tối đa của 1 kèo = sức chứa sân (Court.MaxPlayers) x 1.5, làm tròn xuống. null = sân chưa khai báo sức chứa</summary>
        public static int? MaxLfgPlayers(int? courtMaxPlayers) => courtMaxPlayers is int m && m > 0 ? m * 3 / 2 : null;

        /// <summary>Tổng người chơi của kèo (gồm chủ kèo) vượt MaxLfgPlayers của sân thì trả lỗi</summary>
        private async Task<string?> MaxLfgPlayersErrorAsync(Guid courtId, int totalPlayers)
        {
            var maxPlayers = await _context.Courts.AsNoTracking().Where(c => c.Id == courtId).Select(c => c.MaxPlayers).FirstOrDefaultAsync();
            var cap = MaxLfgPlayers(maxPlayers);
            return cap.HasValue && totalPlayers > cap
                ? $"Sân này tối đa {maxPlayers} người nên kèo tối đa {cap} người (gồm chủ kèo), nhưng kèo có {totalPlayers} người."
                : null;
        }

        /// <summary>
        /// Kiểm tra đội cho kèo đội và trả về các thành viên đang hoạt động (đội trưởng + thành viên chưa rời, tài khoản không bị khóa).
        /// captainId != null: người đó phải là đội trưởng. Đội phải có đúng sideSize thành viên đang hoạt động và (nếu đội có môn) đúng môn của sân
        /// </summary>
        private async Task<(List<Guid>? Members, string? Error, int Code)> TeamLineupAsync(Guid teamId, Guid? captainId, int sideSize, Guid categoryId)
        {
            var team = await _context.Teams.AsNoTracking().Where(t => t.Id == teamId && !t.IsDeleted)
                .Select(t => new { t.Name, t.CreatedById, t.IsLocked, t.SportCategoryId, t.IsAutoGenerated }).FirstOrDefaultAsync();
            if (team == null) return (null, "Không tìm thấy đội.", 404);
            if (team.IsAutoGenerated) return (null, $"Đội {team.Name} là cặp ghép tự động của giải, không dùng để tạo / nhận kèo đội.", 400);
            if (captainId.HasValue && team.CreatedById != captainId.Value) return (null, $"Chỉ đội trưởng mới tạo / nhận kèo thay đội {team.Name}.", 403);
            if (team.IsLocked) return (null, $"Đội {team.Name} đang bị khóa, không thể tham gia kèo.", 400);
            if (team.SportCategoryId.HasValue && team.SportCategoryId != categoryId) return (null, $"Đội {team.Name} thuộc môn khác với môn của sân.", 400);

            var ids = await _context.TeamMembers.Where(m => m.TeamId == teamId && !m.IsDeleted).Select(m => m.AccountId).ToListAsync();
            ids.Add(team.CreatedById);
            var active = await _context.Accounts.Where(a => ids.Contains(a.Id) && a.IsActive && !a.IsDeleted).Select(a => a.Id).ToListAsync();
            if (active.Count != sideSize)
                return (null, $"Kèo {sideSize}v{sideSize} cần đội có đúng {sideSize} thành viên đang hoạt động; đội {team.Name} đang có {active.Count}.", 400);
            return (active, null, 200);
        }

        /// <summary>
        /// Chỉ đội trưởng nhận kèo đội thay cả đội và trả tiền cho cả đội: đội trưởng đội nhận bị giữ PricePerPerson x sideSize
        /// (PricePerPerson = tiền sân / tổng thành viên 2 đội), thành viên không bị giữ tiền (được đội trưởng trả hộ).
        /// Phe chủ kèo: chủ kèo (đội trưởng) đã trả tiền sân nên đồng đội được chủ kèo trả hộ. Ai bị chặn nhận kèo / đội trưởng thiếu tiền thì không giữ tiền.
        /// Đội chủ kèo vào phe A, đội thách đấu phe B; người đại diện (chịu điểm Fair Play) là đội trưởng mỗi đội. Kèo chuyển FILLED.
        /// </summary>
        internal const string FacilityUnavailableMessage = "Cơ sở của kèo đang tạm ngưng hoặc bị khóa, không thể tham gia kèo lúc này.";

        /// <summary>Cơ sở của sân con đang bị Admin khóa, tạm ngưng do khiếu nại quá hạn, hoặc chủ sân bị khóa tài khoản</summary>
        private Task<bool> FacilityUnavailableAsync(Guid courtId) =>
            _context.Courts.Where(c => c.Id == courtId)
                .AnyAsync(c => c.Facility.IsLocked || c.Facility.IsSuspended || !c.Facility.Owner.IsActive);

        private async Task<ApiResponse<object?>> ClaimAsTeamAsync(Guid userId, Guid cardId, Guid challengerTeamId)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.HostTeamId == null || !card.SideSize.HasValue) return Fail<object?>(400, "Kèo này không phải kèo đội, hãy nhận suất bình thường.");
                if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy.");
                if (card.ChallengerTeamId != null || card.Status == LfgCardStatus.FILLED) return Fail<object?>(400, "Kèo đã có đội nhận.");
                if (challengerTeamId == card.HostTeamId) return Fail<object?>(400, "Đội thách đấu phải khác đội của chủ kèo.");

                var booking = await _context.Bookings.Include(b => b.CourtSlot).ThenInclude(s => s.Court).FirstAsync(b => b.Id == card.BookingId);
                if (booking.Status == BookingStatus.CANCELLED) return Fail<object?>(400, "Đặt sân của kèo đã bị hủy.");
                if (booking.CourtSlot.StartTime <= DateTimeOffset.UtcNow) return Fail<object?>(400, "Kèo đã tới giờ chơi, không thể tham gia.");
                if (await FacilityUnavailableAsync(booking.CourtSlot.CourtId)) return Fail<object?>(400, FacilityUnavailableMessage);

                if (!await _context.Accounts.AnyAsync(a => a.Id == userId && a.IsActive && !a.IsDeleted)) return Fail<object?>(403, "Tài khoản của bạn đang bị khóa.");
                if (await OnboardingRules.IsMissingAsync(_context, userId)) return Fail<object?>(403, OnboardingRules.NotCompletedMessage).WithError(ErrorCodes.OnboardingRequired);

                int sideSize = card.SideSize.Value;
                var categoryId = booking.CourtSlot.Court.CategoryId;
                var (challengers, chError, chCode) = await TeamLineupAsync(challengerTeamId, userId, sideSize, categoryId);
                if (chError != null) return Fail<object?>(chCode, chError);
                // Đội chủ kèo: kiểm tra lại số thành viên tại thời điểm nhận (đội có thể đã đổi người từ lúc tạo kèo)
                var (hosts, hostError, hostCode) = await TeamLineupAsync(card.HostTeamId.Value, null, sideSize, categoryId);
                if (hostError != null) return Fail<object?>(hostCode, hostError);
                if (!hosts!.Contains(card.HostId)) return Fail<object?>(400, "Chủ kèo không còn trong đội của kèo, kèo không thể nhận.");
                var (hostTeamElo, _) = await SportRatingHelper.TeamAsync(_context, card.HostTeamId.Value, categoryId);
                var (challengerElo, _) = await SportRatingHelper.TeamAsync(_context, challengerTeamId, categoryId);
                if (Math.Abs(challengerElo - hostTeamElo) > EloRules.LfgMaxGap)
                    return Fail<object?>(400, $"Elo đội bạn ({challengerElo}) chênh {Math.Abs(challengerElo - hostTeamElo)} so với đội chủ kèo ({hostTeamElo}), vượt mức cho phép ±{EloRules.LfgMaxGap}.");

                var both = hosts.Intersect(challengers!).ToList();
                if (both.Count > 0)
                    return Fail<object?>(400, $"{string.Join(", ", await NamesAsync(both))} đang ở cả 2 đội, không thể thi đấu.");

                var payers = hosts.Where(id => id != card.HostId).Concat(challengers!).ToList();
                var names = await _context.Accounts.Where(a => payers.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.FullName);

                // Mọi thành viên phải được phép nhận kèo (điểm Fair Play / bị cấm): không đạt thì không giữ tiền
                var blocked = new List<string>();
                foreach (var id in payers)
                    if (await FairPlayRules.GetClaimBlockReasonAsync(_context, id) != null) blocked.Add(names[id]);
                if (blocked.Count > 0)
                    return Fail<object?>(403, $"Không thể nhận kèo vì {string.Join(", ", blocked)} đang bị chặn tham gia kèo (điểm Fair Play thấp hoặc bị cấm).");

                var price = card.PricePerPerson;
                // Chỉ đội trưởng đội nhận bị giữ tiền (phần cả đội); thành viên 2 đội được đội trưởng của mình trả hộ
                decimal Due(Guid id) => id == userId ? price * sideSize : 0m;
                var captainWallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(userId);
                if (captainWallet.Balance < Due(userId))
                {
                    await tx.RollbackAsync();
                    return new InsufficientBalance(Due(userId), captainWallet.Balance).ToResponse<object?>(
                        $"Chưa giữ tiền vì đội trưởng {names[userId]} không đủ số dư trong ví (cần {Due(userId):N0} Điểm cho cả đội {sideSize} người). Cần đủ số dư rồi nhận lại kèo.");
                }

                var existing = await _context.LfgParticipants.Where(p => p.LfgCardId == cardId && p.UserId != null && payers.Contains(p.UserId.Value) && !p.IsDeleted).ToListAsync();
                var now = DateTimeOffset.UtcNow;
                foreach (var id in payers)
                {
                    bool hostSide = hosts.Contains(id);
                    var p = Reuse(existing, cardId, id, now);
                    p.Side = hostSide ? "A" : "B";
                    p.InvitedById = hostSide ? card.HostId : (id == userId ? null : userId);
                    p.PaidById = null;
                    p.InviteExpiresAt = null;
                    if (id != userId) { MarkPaidBy(p, card, id, hostSide ? card.HostId : userId); continue; }
                    var holdError = await LfgEscrowHelper.HoldAmountAsync(_context, _walletRepo, card, p, id, Due(id));
                    if (holdError != null) { await tx.RollbackAsync(); return holdError.ToResponse<object?>($"{names[id]}: {holdError}"); }
                    p.Status = LfgParticipantStatus.ACCEPTED;
                    p.RespondedAt = now;
                    p.QrCode = QrTokens.New(QrTokens.LfgPrefix);
                }

                card.ChallengerTeamId = challengerTeamId;
                card.SlotsNeeded = 0;
                card.Status = LfgCardStatus.FILLED;
                ActivityLog.Add(_context, userId, ActivityLog.ClaimLfg, categoryId, booking.CourtSlot.Court.FacilityId, card.Id, booking.CourtSlot.StartTime);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var teamNames = await _context.Teams.AsNoTracking().Where(t => t.Id == challengerTeamId || t.Id == card.HostTeamId)
                    .ToDictionaryAsync(t => t.Id, t => t.Name);
                string challengerName = teamNames.GetValueOrDefault(challengerTeamId) ?? "Đội thách đấu";
                string hostTeamName = teamNames.GetValueOrDefault(card.HostTeamId.Value) ?? "đội chủ kèo";
                string when = VietnamTime.Format(booking.CourtSlot.StartTime);
                string challengerPaid = $"giữ {price * sideSize:N0} Điểm của đội trưởng đội {challengerName} cho cả đội";
                await NotifySafelyAsync(card.HostId, "Có đội nhận kèo",
                    $"Đội {challengerName} đã nhận kèo {sideSize}v{sideSize} của đội {hostTeamName} ({when}). Đã {challengerPaid}.", NotificationReferenceTypes.LfgCard, cardId);
                foreach (var id in payers)
                    await NotifySafelyAsync(id, "Đội của bạn đã vào kèo",
                        $"Kèo {hostTeamName} vs {challengerName} ({when}) đã chốt đội. "
                        + (Due(id) == 0 ? "Đội trưởng đã trả phần của bạn" : $"Hệ thống giữ {Due(id):N0} Điểm cho cả đội") + "; vé QR đã sẵn sàng.", NotificationReferenceTypes.LfgCard, cardId);
                await NotifyFilledAsync(card, booking.CourtSlot.StartTime);
                await SendLfgTicketEmailsAsync(cardId, payers);

                decimal totalHeld = Due(userId);
                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đội {challengerName} đã nhận kèo. Đã {challengerPaid}; kèo đã đủ người.",
                    Data = new { lfgCardId = card.Id, challengerTeamId, sideSize, pricePerPerson = price, heldParticipants = 1, totalHeld }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Team claim LFG {CardId} failed", cardId);
                return Fail<object?>(500, "Nhận kèo thất bại, vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<object?>> ApproveAsync(Guid hostId, Guid cardId, Guid userId)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.HostId != hostId) return Fail<object?>(403, "Chỉ chủ kèo mới có quyền duyệt.");
                if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy.");
                if (card.SlotsNeeded <= 0) return Fail<object?>(400, "Kèo đã đủ người.");

                var startTime = await _context.Bookings.Where(b => b.Id == card.BookingId).Select(b => b.CourtSlot.StartTime).FirstAsync();
                if (startTime <= DateTimeOffset.UtcNow) return Fail<object?>(400, "Kèo đã tới giờ chơi.");

                var participant = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == userId && !p.IsDeleted);
                if (participant == null || participant.Status != LfgParticipantStatus.PENDING)
                    return Fail<object?>(404, "Không có yêu cầu tham gia đang chờ duyệt của người này.");
                if (participant.InvitedById.HasValue)
                    return Fail<object?>(400, "Người này đi cùng nhóm, hãy duyệt người đã gửi yêu cầu cho cả nhóm.");

                var friendRows = await _context.LfgParticipants
                    .Where(p => p.LfgCardId == cardId && p.InvitedById == userId && !p.IsDeleted && p.Status == LfgParticipantStatus.PENDING).ToListAsync();
                int groupSize = 1 + friendRows.Count;
                if (card.SlotsNeeded < groupSize) return Fail<object?>(400, $"Kèo chỉ còn {card.SlotsNeeded} suất, không đủ cho nhóm {groupSize} người.");
                if (card.SideSize.HasValue)
                {
                    var (roomA, roomB) = await SideRoomAsync(card);
                    int room = participant.Side == "A" ? roomA : roomB;
                    if (room < groupSize) return Fail<object?>(400, $"Phe {participant.Side} chỉ còn {room} chỗ, không đủ cho nhóm {groupSize} người.");
                }

                var payMode = friendRows.Any(f => f.PaidById == userId) ? PayModePayer : PayModeSelf;
                var expires = InviteExpiry(DateTimeOffset.UtcNow, startTime);
                var payError = await AdmitGroupAsync(card, participant, friendRows, payMode, expires);
                if (payError != null)
                {
                    await tx.RollbackAsync();
                    return Fail<object?>(400, "Không thể duyệt vì người chơi không đủ tiền. " + payError);
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                await NotifySafelyAsync(userId, "Bạn đã được duyệt vào kèo",
                    $"Chủ kèo đã duyệt bạn" + (friendRows.Count > 0 ? $" và {friendRows.Count} người đi cùng" : "")
                    + $". Đã tạm giữ {participant.AmountPaid:N0} Điểm trong ví của bạn, vé QR đã sẵn sàng.", NotificationReferenceTypes.LfgCard, cardId);
                var userName = await NameAsync(userId);
                await NotifyFriendsAsync(friendRows.Select(f => f.UserId!.Value).ToList(), payMode, userName, card, card.PricePerPerson, expires);
                if (card.Status == LfgCardStatus.FILLED) await NotifyFilledAsync(card, startTime);
                await SendLfgTicketEmailsAsync(cardId, friendRows.Select(f => f.UserId!.Value).Append(userId));
                return new ApiResponse<object?> { StatusCode = 200, Message = friendRows.Count == 0 ? "Đã duyệt người chơi vào kèo." : $"Đã duyệt nhóm {groupSize} người vào kèo.", Data = new { remainingSlots = card.SlotsNeeded } };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Approve LFG {CardId} failed", cardId);
                return Fail<object?>(500, "Duyệt thất bại, vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<object?>> RejectAsync(Guid hostId, Guid cardId, Guid userId)
        {
            var card = await _context.LfgCards.FirstOrDefaultAsync(c => c.Id == cardId && !c.IsDeleted);
            if (card == null) return Fail<object?>(404, "Không tìm thấy kèo.");
            if (card.HostId != hostId) return Fail<object?>(403, "Chỉ chủ kèo mới có quyền từ chối.");

            var participant = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == userId && !p.IsDeleted);
            if (participant == null || participant.Status != LfgParticipantStatus.PENDING)
                return Fail<object?>(404, "Không có yêu cầu tham gia đang chờ duyệt của người này.");
            if (participant.InvitedById.HasValue)
                return Fail<object?>(400, "Người này đi cùng nhóm, hãy từ chối người đã gửi yêu cầu cho cả nhóm.");

            var friends = await _context.LfgParticipants
                .Where(p => p.LfgCardId == cardId && p.InvitedById == userId && !p.IsDeleted && p.Status == LfgParticipantStatus.PENDING).ToListAsync();
            foreach (var p in friends.Prepend(participant))
            {
                p.Status = LfgParticipantStatus.REJECTED;
                p.RespondedAt = DateTimeOffset.UtcNow;
            }
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(userId, "Yêu cầu vào kèo bị từ chối", "Chủ kèo đã từ chối yêu cầu tham gia của bạn" + (friends.Count > 0 ? " và nhóm đi cùng." : "."), NotificationReferenceTypes.LfgCard, cardId);
            return new ApiResponse<object?> { StatusCode = 200, Message = friends.Count == 0 ? "Đã từ chối yêu cầu tham gia." : $"Đã từ chối yêu cầu của nhóm {friends.Count + 1} người." };
        }

        /// <summary>Người được mời (INVITED) tự xác nhận: tạm giữ phần tiền của mình và nhận vé</summary>
        public async Task<ApiResponse<object?>> AcceptInvitationAsync(Guid userId, Guid cardId)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy.");
                var participant = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == userId && !p.IsDeleted);
                if (participant == null || participant.Status != LfgParticipantStatus.INVITED)
                    return Fail<object?>(404, "Bạn không có lời mời đang chờ xác nhận trong kèo này.");
                if (participant.InviteExpiresAt <= DateTimeOffset.UtcNow)
                    return Fail<object?>(400, "Lời mời đã quá hạn xác nhận.");

                var userActive = await _context.Accounts.AnyAsync(a => a.Id == userId && a.IsActive && !a.IsDeleted);
                if (!userActive) return Fail<object?>(403, "Tài khoản của bạn đang bị khóa.");

                var holdError = await LfgEscrowHelper.HoldAsync(_context, _walletRepo, card, participant, userId);
                if (holdError != null)
                {
                    await tx.RollbackAsync();
                    return holdError.ToResponse<object?>();
                }
                participant.Status = LfgParticipantStatus.ACCEPTED;
                participant.RespondedAt = DateTimeOffset.UtcNow;
                participant.InviteExpiresAt = null;
                participant.QrCode = QrTokens.New(QrTokens.LfgPrefix);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var userName = await NameAsync(userId);
                if (participant.InvitedById.HasValue)
                    await NotifySafelyAsync(participant.InvitedById.Value, "Bạn bè đã xác nhận vào kèo", $"{userName} đã xác nhận và trả phần của mình trong kèo.", NotificationReferenceTypes.LfgCard, cardId);
                if (participant.InvitedById != card.HostId)
                    await NotifySafelyAsync(card.HostId, "Có người vào kèo", $"{userName} đã xác nhận vào kèo của bạn.", NotificationReferenceTypes.LfgCard, cardId);
                await SendLfgTicketEmailsAsync(cardId, new[] { userId });
                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đã xác nhận vào kèo. Đã tạm giữ {participant.AmountPaid:N0} Điểm trong ví của bạn; tiền được tính vào tiền sân khi bạn check-in hoặc sau giờ chơi.",
                    Data = new { lfgCardId = cardId, status = participant.Status.ToString(), amountPaid = participant.AmountPaid, side = participant.Side }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Accept LFG invitation {CardId} failed", cardId);
                return Fail<object?>(500, "Xác nhận thất bại, vui lòng thử lại sau.");
            }
        }

        /// <summary>Người được mời từ chối: trả suất giữ chỗ lại cho kèo</summary>
        public async Task<ApiResponse<object?>> DeclineInvitationAsync(Guid userId, Guid cardId)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                var participant = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == userId && !p.IsDeleted);
                if (participant == null || participant.Status != LfgParticipantStatus.INVITED)
                    return Fail<object?>(404, "Bạn không có lời mời đang chờ xác nhận trong kèo này.");

                participant.Status = LfgParticipantStatus.DECLINED;
                participant.RespondedAt = DateTimeOffset.UtcNow;
                participant.InviteExpiresAt = null;
                if (card.Status != LfgCardStatus.CANCELLED) ReopenSlots(card, 1);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var userName = await NameAsync(userId);
                foreach (var target in new[] { participant.InvitedById, (Guid?)card.HostId }.Where(x => x.HasValue).Distinct())
                    await NotifySafelyAsync(target!.Value, "Bạn bè từ chối lời mời", $"{userName} đã từ chối lời mời vào kèo. Kèo được mở lại 1 suất.", NotificationReferenceTypes.LfgCard, cardId);
                return new ApiResponse<object?> { StatusCode = 200, Message = "Đã từ chối lời mời vào kèo." };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Decline LFG invitation {CardId} failed", cardId);
                return Fail<object?>(500, "Từ chối thất bại, vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<object?>> LeaveAsync(Guid userId, Guid cardId, string? reason = null)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.HostId == userId) return Fail<object?>(400, $"Chủ kèo không thể rời kèo. Hãy hủy kèo (tiền sân hoàn theo chính sách hủy: {BookingCancelPolicy.TiersLabel}).");

                var participant = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == userId && !p.IsDeleted);
                if (participant == null || (participant.Status != LfgParticipantStatus.ACCEPTED && participant.Status != LfgParticipantStatus.PENDING && participant.Status != LfgParticipantStatus.INVITED))
                    return Fail<object?>(404, "Bạn không tham gia kèo này.");

                if (participant.Status == LfgParticipantStatus.INVITED)
                {
                    await tx.RollbackAsync();
                    return await DeclineInvitationAsync(userId, cardId);
                }

                // Rút yêu cầu đang chờ duyệt: chưa trừ tiền nên không cần hoàn (rút cả nhóm đi cùng)
                if (participant.Status == LfgParticipantStatus.PENDING)
                {
                    var pendingFriends = await _context.LfgParticipants
                        .Where(p => p.LfgCardId == cardId && p.InvitedById == userId && !p.IsDeleted && p.Status == LfgParticipantStatus.PENDING).ToListAsync();
                    foreach (var p in pendingFriends.Prepend(participant))
                    {
                        p.Status = LfgParticipantStatus.CANCELLED;
                        p.RespondedAt = DateTimeOffset.UtcNow;
                    }
                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Đã hủy yêu cầu tham gia kèo." };
                }

                if (participant.IsCheckedIn) return Fail<object?>(400, "Bạn đã check-in, không thể hủy suất.");
                if (LfgRules.ValidateReason(reason) is string reasonError) return Fail<object?>(400, reasonError);
                reason = reason!.Trim();
                var startTime = await _context.Bookings.Where(b => b.Id == card.BookingId).Select(b => b.CourtSlot.StartTime).FirstAsync();
                var now = DateTimeOffset.UtcNow;
                if (startTime <= now) return Fail<object?>(400, "Kèo đã tới giờ chơi, không thể hủy suất.");
                var userName = await NameAsync(userId);

                if (LfgRules.IsLocked(startTime, now))
                {
                    // Kèo đã chốt (trong 48 giờ trước giờ chơi): tuyệt đối không hoàn tiền, suất không mở lại.
                    // Tiền đang giữ của người bùng kèo chuyển thẳng vào số dư của chủ kèo để đền bù, không qua nền tảng.
                    // Người được trả hộ rời: phần tiền nằm trong ví người trả hộ (chủ kèo trả hộ thì tiền vốn đã là của chủ kèo).
                    decimal forfeited = 0;
                    if (participant.PaidById.HasValue)
                    {
                        if (participant.PaidById != card.HostId)
                        {
                            var payer = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == participant.PaidById && !p.IsDeleted);
                            if (payer != null) forfeited = await LfgEscrowHelper.ForfeitToHostAsync(_context, _walletRepo, _logger, payer, card, card.PricePerPerson);
                        }
                        participant.PaymentStatus = PaymentStatus.RELEASED;
                        participant.SettledAt = now;
                    }
                    else
                    {
                        forfeited = await LfgEscrowHelper.ForfeitToHostAsync(_context, _walletRepo, _logger, participant, card, participant.AmountPaid);
                    }
                    participant.Status = LfgParticipantStatus.LEFT;
                    participant.RespondedAt = now;
                    participant.QrCode = null;
                    participant.CancelReason = reason;
                    // Bùng kèo bị trừ điểm Fair Play (kèo đối kháng thì trừ người đại diện)
                    var target = LfgRules.Representative(card.SideSize, userId, participant.InvitedById);
                    var penalty = await FairPlayRules.ApplyAsync(_context, target, FairPlayRules.LateCancelPenalty, FairPlayRules.SourceCancel,
                        target == userId ? $"Hủy suất kèo LFG đã chốt (trong vòng {LfgRules.LockLabel} trước giờ chơi): {reason}" : $"Người trong nhóm bạn đại diện hủy suất kèo LFG đã chốt: {reason}", cardId);
                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();

                    await NotifySafelyAsync(card.HostId, "Có người hủy suất",
                        $"{userName} đã hủy suất trong kèo đã chốt. Lý do: {reason}."
                        + (forfeited > 0 ? $" Bạn được đền bù {forfeited:N0} Điểm vào số dư ví." : ""), NotificationReferenceTypes.LfgCard, cardId);
                    return new ApiResponse<object?>
                    {
                        StatusCode = 200,
                        Message = $"Đã hủy suất. Kèo đã chốt (trong vòng {LfgRules.LockLabel} trước giờ chơi) nên tiền không được hoàn"
                            + (forfeited > 0 ? $"; {forfeited:N0} Điểm đã chuyển cho chủ kèo để đền bù." : ".")
                            + (penalty != 0 ? $" Bị trừ {Math.Abs(penalty):0.##} điểm Fair Play vì hủy suất kèo đã chốt." : "")
                    };
                }

                // Chưa chốt: hoàn theo bậc thang như hủy đơn đặt sân (từ 7 ngày 100%, từ 3 ngày 80%, từ 48 giờ 50%);
                // phần không hoàn chuyển cho chủ kèo để bù tiền sân. Người được trả hộ tự rời thì tính trên phần tiền của người đã trả hộ
                var (_, refundPercent, _) = BookingCancelPolicy.Evaluate(startTime - now, false, false);
                decimal refunded, forfeitedToHost = 0;
                if (participant.PaidById.HasValue)
                {
                    if (participant.PaidById != card.HostId && refundPercent < 100)
                    {
                        var payer = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == participant.PaidById && !p.IsDeleted);
                        if (payer != null && payer.PaymentStatus == PaymentStatus.HELD)
                        {
                            forfeitedToHost = await LfgEscrowHelper.ForfeitToHostAsync(_context, _walletRepo, _logger, payer, card, Kept(card.PricePerPerson, refundPercent));
                            participant.PaymentStatus = PaymentStatus.REFUNDED;
                            participant.SettledAt = now;
                            var shareErr = await LfgEscrowHelper.RefundShareAsync(_context, _walletRepo, _logger, payer, card, card.PricePerPerson - forfeitedToHost, allowHostNegative: false);
                            if (shareErr != null) { await tx.RollbackAsync(); return Fail<object?>(400, shareErr); }
                        }
                        else
                        {
                            var err = await RefundToPayerAsync(card, participant);
                            if (err != null) { await tx.RollbackAsync(); return Fail<object?>(400, err); }
                        }
                    }
                    else
                    {
                        var err = await RefundToPayerAsync(card, participant);
                        if (err != null) { await tx.RollbackAsync(); return Fail<object?>(400, err); }
                    }
                    refunded = 0;
                }
                else
                {
                    if (refundPercent < 100 && participant.PaymentStatus == PaymentStatus.HELD)
                        forfeitedToHost = await LfgEscrowHelper.ForfeitToHostAsync(_context, _walletRepo, _logger, participant, card, Kept(participant.AmountPaid, refundPercent));
                    var (result, refundError) = await LfgEscrowHelper.RefundAsync(_context, _walletRepo, _logger, participant, card, allowHostNegative: false);
                    if (refundError != null) { await tx.RollbackAsync(); return Fail<object?>(400, refundError); }
                    refunded = result?.Amount ?? 0;
                }

                // Người trả hộ rời kèo: những người được trả hộ cũng rời theo (tiền của họ đã nằm trong phần vừa hoàn)
                var paidFriends = await _context.LfgParticipants
                    .Where(p => p.LfgCardId == cardId && p.PaidById == userId && !p.IsDeleted && p.Status == LfgParticipantStatus.ACCEPTED && !p.IsCheckedIn).ToListAsync();
                foreach (var f in paidFriends)
                {
                    f.Status = LfgParticipantStatus.LEFT;
                    f.RespondedAt = now;
                    f.QrCode = null;
                    f.PaymentStatus = PaymentStatus.REFUNDED;
                    f.SettledAt = now;
                    f.CancelReason = $"Người trả hộ hủy suất: {reason}";
                }

                participant.Status = LfgParticipantStatus.LEFT;
                participant.RespondedAt = now;
                participant.QrCode = null;
                participant.CancelReason = reason;
                ReopenSlots(card, 1 + paidFriends.Count);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                await NotifySafelyAsync(card.HostId, "Có người hủy suất",
                    $"{userName} đã hủy suất trong kèo của bạn" + (paidFriends.Count > 0 ? $" cùng {paidFriends.Count} người được trả hộ" : "") + $". Lý do: {reason}. Kèo được mở lại {1 + paidFriends.Count} suất."
                    + (forfeitedToHost > 0 ? $" Bạn được đền bù {forfeitedToHost:N0} Điểm vào số dư ví." : ""), NotificationReferenceTypes.LfgCard, cardId);
                foreach (var f in paidFriends)
                    await NotifySafelyAsync(f.UserId!.Value, "Bạn đã rời kèo", $"{userName} (người trả hộ bạn) đã hủy suất nên suất của bạn cũng bị hủy.", NotificationReferenceTypes.LfgCard, cardId);
                if (participant.PaidById.HasValue)
                    await NotifySafelyAsync(participant.PaidById.Value, "Bạn bè đã rời kèo", $"{userName} đã hủy suất. Bạn được hoàn {card.PricePerPerson - forfeitedToHost:N0} Điểm đã trả hộ ({refundPercent:0.##}% theo chính sách hủy).", NotificationReferenceTypes.LfgCard, cardId);
                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = participant.PaidById.HasValue ? "Đã hủy suất. Phần tiền được trả hộ đã hoàn lại cho người trả hộ."
                        : $"Đã hủy suất và được hoàn {refunded:N0} Điểm ({refundPercent:0.##}% theo chính sách hủy)."
                            + (forfeitedToHost > 0 ? $" {forfeitedToHost:N0} Điểm chuyển cho chủ kèo để đền bù." : "")
                            + (paidFriends.Count > 0 ? $" {paidFriends.Count} người bạn trả hộ cũng đã rời kèo." : "")
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Leave LFG {CardId} failed", cardId);
                return Fail<object?>(500, "Hủy suất thất bại, vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<object?>> RemoveParticipantAsync(Guid hostId, Guid cardId, Guid userId)
            => await RemoveMemberAsync(hostId, cardId, userId, asHost: true);

        /// <summary>Người đã mời bạn bè (chủ kèo hoặc người nhận nhiều suất) bỏ bớt một người trong nhóm của mình</summary>
        public async Task<ApiResponse<object?>> RemoveGroupMemberAsync(Guid leaderId, Guid cardId, Guid friendId)
            => await RemoveMemberAsync(leaderId, cardId, friendId, asHost: false);

        private async Task<ApiResponse<object?>> RemoveMemberAsync(Guid actorId, Guid cardId, Guid userId, bool asHost)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (asHost && card.HostId != actorId) return Fail<object?>(403, "Chỉ chủ kèo mới có quyền loại người chơi.");
                if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy.");

                var participant = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == userId && !p.IsDeleted);
                if (participant == null || (participant.Status != LfgParticipantStatus.ACCEPTED && participant.Status != LfgParticipantStatus.INVITED))
                    return Fail<object?>(404, asHost ? "Người này không có trong kèo. Với yêu cầu đang chờ, hãy dùng chức năng từ chối." : "Người này không có trong nhóm của bạn ở kèo này.");
                if (!asHost && participant.InvitedById != actorId)
                    return Fail<object?>(403, "Bạn chỉ được bỏ những người do chính bạn mời đi cùng.");
                if (participant.IsCheckedIn) return Fail<object?>(400, "Người chơi đã check-in, không thể loại.");

                var startTime = await _context.Bookings.Where(b => b.Id == card.BookingId).Select(b => b.CourtSlot.StartTime).FirstAsync();
                if (startTime <= DateTimeOffset.UtcNow) return Fail<object?>(400, "Kèo đã tới giờ chơi, không thể loại người chơi.");
                if (participant.Status == LfgParticipantStatus.ACCEPTED && LfgRules.IsLocked(startTime, DateTimeOffset.UtcNow))
                    return Fail<object?>(400, $"Kèo đã chốt (trong {LfgRules.LockLabel} trước giờ chơi), không thể loại người chơi.");

                string refundNote = "";
                if (participant.Status == LfgParticipantStatus.ACCEPTED)
                {
                    if (participant.PaidById.HasValue)
                    {
                        var err = await RefundToPayerAsync(card, participant);
                        if (err != null) { await tx.RollbackAsync(); return Fail<object?>(400, err); }
                        if (participant.PaidById != card.HostId) refundNote = $" Hoàn {card.PricePerPerson:N0} Điểm cho người trả hộ.";
                    }
                    else
                    {
                        // Người tự trả: mở khóa 100% tiền đang tạm giữ (gồm cả phần đã trả hộ bạn bè)
                        var (result, refundError) = await LfgEscrowHelper.RefundAsync(_context, _walletRepo, _logger, participant, card, allowHostNegative: false);
                        if (refundError != null) { await tx.RollbackAsync(); return Fail<object?>(400, refundError); }
                        refundNote = $" Hoàn {result?.Amount ?? 0:N0} Điểm cho người chơi.";
                    }
                }

                // Bỏ người đã trả hộ: những người được người này trả hộ cũng bị bỏ theo (tiền của họ nằm trong phần vừa hoàn)
                var paidFriends = await _context.LfgParticipants
                    .Where(p => p.LfgCardId == cardId && p.PaidById == userId && !p.IsDeleted && p.Status == LfgParticipantStatus.ACCEPTED && !p.IsCheckedIn).ToListAsync();
                foreach (var f in paidFriends)
                {
                    f.Status = LfgParticipantStatus.REMOVED;
                    f.RespondedAt = DateTimeOffset.UtcNow;
                    f.QrCode = null;
                    f.PaymentStatus = PaymentStatus.REFUNDED;
                    f.SettledAt = DateTimeOffset.UtcNow;
                }

                bool wasInvited = participant.Status == LfgParticipantStatus.INVITED;
                participant.Status = LfgParticipantStatus.REMOVED;
                participant.RespondedAt = DateTimeOffset.UtcNow;
                participant.QrCode = null;
                participant.InviteExpiresAt = null;
                ReopenSlots(card, 1 + paidFriends.Count);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var actorName = await NameAsync(actorId);
                foreach (var f in paidFriends)
                    await NotifySafelyAsync(f.UserId!.Value, "Bạn đã bị loại khỏi kèo", "Người trả hộ suất của bạn đã bị loại khỏi kèo nên suất của bạn cũng bị hủy.", NotificationReferenceTypes.LfgCard, cardId);
                await NotifySafelyAsync(userId, wasInvited ? "Lời mời vào kèo đã bị hủy" : "Bạn đã bị loại khỏi kèo",
                    (wasInvited ? $"{actorName} đã hủy lời mời bạn vào kèo." : $"{actorName} đã bỏ bạn khỏi kèo.")
                    + (participant.PaidById == null && participant.AmountPaid > 0 && !wasInvited ? $" Bạn được hoàn {participant.AmountPaid:N0} Điểm." : ""), NotificationReferenceTypes.LfgCard, cardId);
                if (!asHost)
                    await NotifySafelyAsync(card.HostId, "Kèo được mở lại 1 suất", $"{actorName} đã bỏ bớt 1 người trong nhóm của mình.", NotificationReferenceTypes.LfgCard, cardId);
                return new ApiResponse<object?> { StatusCode = 200, Message = (wasInvited ? "Đã hủy lời mời, kèo được mở lại 1 suất." : "Đã bỏ người chơi khỏi kèo, kèo được mở lại 1 suất.") + refundNote };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Remove LFG participant {CardId} failed", cardId);
                return Fail<object?>(500, "Loại người chơi thất bại, vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<LfgQrTicketResponse?>> GetQrTicketAsync(Guid userId, Guid cardId)
        {
            var card = await _context.LfgCards.AsNoTracking()
                .Where(c => c.Id == cardId && !c.IsDeleted)
                .Select(c => new
                {
                    c.HostId,
                    c.BookingId,
                    c.Status,
                    FacilityName = c.Booking.CourtSlot.Court.Facility.Name,
                    CourtName = c.Booking.CourtSlot.Court.Name,
                    c.Booking.CourtSlot.StartTime,
                    c.Booking.CourtSlot.EndTime
                })
                .FirstOrDefaultAsync();
            if (card == null) return Fail<LfgQrTicketResponse?>(404, "Không tìm thấy kèo.");
            if (card.Status == LfgCardStatus.CANCELLED) return Fail<LfgQrTicketResponse?>(400, "Kèo đã bị hủy.");
            if (card.HostId == userId)
                return Fail<LfgQrTicketResponse?>(400, $"Chủ kèo dùng vé của đơn đặt sân: GET /api/v1/bookings/{card.BookingId}/qr-ticket");

            var participant = await _context.LfgParticipants.AsNoTracking()
                .FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == userId && !p.IsDeleted);
            if (participant?.Status == LfgParticipantStatus.INVITED)
                return Fail<LfgQrTicketResponse?>(403, "Bạn cần xác nhận lời mời và trả phần của mình trước khi nhận vé.");
            if (participant == null || participant.Status != LfgParticipantStatus.ACCEPTED || participant.QrCode == null)
                return Fail<LfgQrTicketResponse?>(403, "Bạn chưa được vào kèo này nên chưa có vé.");

            int openBefore = await PlatformSettings.GetCheckInOpenBeforeMinutesAsync(_context);
            return new ApiResponse<LfgQrTicketResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = new LfgQrTicketResponse
                {
                    LfgCardId = cardId,
                    // Mã tĩnh cố định theo vé (không đổi theo thời gian)
                    QrCode = participant.QrCode,
                    FacilityName = card.FacilityName,
                    CourtName = card.CourtName,
                    StartTime = card.StartTime,
                    EndTime = card.EndTime,
                    IsCheckedIn = participant.IsCheckedIn,
                    CheckInOpenBeforeMinutes = openBefore,
                    CheckInOpensAt = VietnamTime.ToVietnam(card.StartTime.AddMinutes(-openBefore))
                }
            };
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        /// <summary>
        /// Cho người nhận suất và nhóm đi cùng vào kèo: giữ tiền người nhận (phần mình + phần trả hộ nếu PAYER),
        /// bạn trả hộ vào luôn, bạn tự trả được giữ chỗ (INVITED) chờ xác nhận. Trừ số suất còn lại theo cả nhóm
        /// </summary>
        /// <summary>Gửi email vé kèm mã QR cho những người vừa vào kèo (đã xác nhận, có vé, email đã xác thực); lỗi SMTP không làm hỏng nghiệp vụ</summary>
        private async Task SendLfgTicketEmailsAsync(Guid cardId, IEnumerable<Guid> userIds)
        {
            if (!_emailSender.IsConfigured) return;
            var ids = userIds.ToList();
            var tickets = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.LfgCardId == cardId && p.UserId != null && ids.Contains(p.UserId.Value) && !p.IsDeleted
                    && p.Status == LfgParticipantStatus.ACCEPTED && p.QrCode != null && p.User!.IsEmailVerified)
                .Select(p => new
                {
                    p.User!.Email, p.User.FullName, p.QrCode, p.Side,
                    Facility = p.LfgCard.Booking.CourtSlot.Court.Facility.Name, Court = p.LfgCard.Booking.CourtSlot.Court.Name,
                    p.LfgCard.Booking.CourtSlot.StartTime, p.LfgCard.Booking.CourtSlot.EndTime
                })
                .ToListAsync();
            foreach (var t in tickets)
            {
                var details = new List<(string, string)> { ("Sân", $"{t.Facility} - {t.Court}"),
                    ("Thời gian", $"{VietnamTime.Format(t.StartTime)} – {VietnamTime.ToVietnam(t.EndTime):HH:mm}") };
                if (!string.IsNullOrEmpty(t.Side)) details.Add(("Phe", t.Side));
                await TicketEmail.SendAsync(_emailSender, _logger, t.Email, t.FullName, "Vé kèo LFG SportNexus",
                    "Bạn đã vào kèo thành công:", details, t.QrCode);
            }
        }

        private async Task<InsufficientBalance?> AdmitGroupAsync(LfgCard card, LfgParticipant leader, List<LfgParticipant> friends, string payMode, DateTimeOffset expires)
        {
            int paidFor = payMode == PayModePayer ? friends.Count : 0;
            var leaderId = leader.UserId!.Value;
            var holdError = await LfgEscrowHelper.HoldAmountAsync(_context, _walletRepo, card, leader, leaderId, card.PricePerPerson * (1 + paidFor));
            if (holdError != null) return holdError;

            var now = DateTimeOffset.UtcNow;
            leader.Status = LfgParticipantStatus.ACCEPTED;
            leader.RespondedAt = now;
            leader.QrCode = QrTokens.New(QrTokens.LfgPrefix);
            foreach (var f in friends)
            {
                if (payMode == PayModePayer) MarkPaidBy(f, card, f.UserId!.Value, leaderId);
                else
                {
                    f.Status = LfgParticipantStatus.INVITED;
                    f.InviteExpiresAt = expires;
                    f.PaymentStatus = PaymentStatus.PENDING;
                    f.AmountPaid = 0;
                    f.QrCode = null;
                }
            }

            card.SlotsNeeded -= 1 + friends.Count;
            if (card.SlotsNeeded <= 0)
            {
                card.SlotsNeeded = 0;
                card.Status = LfgCardStatus.FILLED;
            }
            return null;
        }

        /// <summary>Suất được trả hộ: vào kèo luôn, không giữ tiền của chính người đó (tiền nằm trong phần người trả hộ)</summary>
        private static void MarkPaidBy(LfgParticipant p, LfgCard card, Guid userId, Guid payerId)
        {
            p.Status = LfgParticipantStatus.ACCEPTED;
            p.PaidById = payerId;
            p.PaymentStatus = PaymentStatus.HELD;
            p.AmountPaid = 0;
            p.RespondedAt = DateTimeOffset.UtcNow;
            p.QrCode = QrTokens.New(QrTokens.LfgPrefix);
            p.InviteExpiresAt = null;
        }

        /// <summary>Hoàn 1 phần tiền cho người đã trả hộ suất này (chủ kèo trả hộ thì không có gì để hoàn)</summary>
        /// <summary>Phần không được hoàn (chuyển cho chủ kèo) khi hoàn refundPercent%</summary>
        private static decimal Kept(decimal amount, decimal refundPercent) => amount - Math.Round(amount * refundPercent / 100m, 0);

        private async Task<string?> RefundToPayerAsync(LfgCard card, LfgParticipant paidRow)
        {
            paidRow.PaymentStatus = PaymentStatus.REFUNDED;
            paidRow.SettledAt = DateTimeOffset.UtcNow;
            if (!paidRow.PaidById.HasValue || paidRow.PaidById == card.HostId) return null;
            var payer = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == card.Id && p.UserId == paidRow.PaidById && !p.IsDeleted);
            if (payer == null) return null;
            return await LfgEscrowHelper.RefundShareAsync(_context, _walletRepo, _logger, payer, card, card.PricePerPerson, allowHostNegative: false);
        }

        private static LfgParticipant NewFriendRow(Guid cardId, Guid userId, Guid invitedBy, string? side, DateTimeOffset now) => new()
        {
            Id = Guid.NewGuid(), LfgCardId = cardId, UserId = userId, InvitedById = invitedBy, Side = side,
            JoinedAt = now, PaymentStatus = PaymentStatus.PENDING
        };

        /// <summary>Dùng lại bản ghi cũ (đã rời / bị từ chối / đã hủy) nếu có, không thì tạo mới</summary>
        private LfgParticipant Reuse(List<LfgParticipant> existing, Guid cardId, Guid userId, DateTimeOffset now)
        {
            var p = existing.FirstOrDefault(e => e.UserId == userId);
            if (p == null)
            {
                p = new LfgParticipant { Id = Guid.NewGuid(), LfgCardId = cardId, UserId = userId };
                _context.LfgParticipants.Add(p);
            }
            p.JoinedAt = now;
            p.RespondedAt = null;
            p.AmountPaid = 0;
            p.PaymentStatus = PaymentStatus.PENDING;
            p.SettledAt = null;
            p.QrCode = null;
            p.IsCheckedIn = false;
            return p;
        }

        /// <summary>Số chỗ còn trống mỗi phe (chủ kèo tính vào phe A); tính người đã vào và người đang được giữ chỗ</summary>
        private async Task<(int A, int B)> SideRoomAsync(LfgCard card)
        {
            var counts = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.LfgCardId == card.Id && !p.IsDeleted && (p.Status == LfgParticipantStatus.ACCEPTED || p.Status == LfgParticipantStatus.INVITED))
                .GroupBy(p => p.Side).Select(g => new { Side = g.Key, Count = g.Count() }).ToListAsync();
            int size = card.SideSize ?? 0;
            int a = size - 1 - (counts.FirstOrDefault(c => c.Side == "A")?.Count ?? 0);
            int b = size - (counts.FirstOrDefault(c => c.Side == "B")?.Count ?? 0);
            return (Math.Max(0, a), Math.Max(0, b));
        }

        private async Task<string?> ValidateFriendsAsync(List<Guid> friendIds)
        {
            if (friendIds.Count == 0) return null;
            var found = await _context.Accounts.AsNoTracking().Where(a => friendIds.Contains(a.Id) && !a.IsDeleted)
                .Select(a => new { a.Id, a.FullName, a.IsActive, a.RoleId, a.OnboardingCompletedAt }).ToListAsync();
            if (found.Count != friendIds.Count) return "Có tài khoản bạn bè không tồn tại.";
            var locked = found.FirstOrDefault(a => !a.IsActive);
            if (locked != null) return $"Tài khoản {locked.FullName} đang bị khóa, không thể đi cùng.";
            var notPlayer = found.FirstOrDefault(a => a.RoleId != RoleIds.Player);
            if (notPlayer != null) return $"{notPlayer.FullName} không phải tài khoản người chơi, không thể đi cùng.";
            var notOnboarded = found.FirstOrDefault(a => a.OnboardingCompletedAt == null);
            if (notOnboarded != null) return $"{notOnboarded.FullName} chưa hoàn thành khảo sát người chơi nên chưa thể vào kèo.";
            foreach (var f in found)
            {
                var block = await FairPlayRules.GetClaimBlockReasonAsync(_context, f.Id);
                if (block != null) return $"{f.FullName} không thể vào kèo: {block}";
            }
            return null;
        }

        /// <summary>Hạn tự xác nhận: 24 giờ, nhưng không quá hạn chốt kèo (2 ngày trước giờ chơi)</summary>
        private static DateTimeOffset InviteExpiry(DateTimeOffset now, DateTimeOffset startTime)
        {
            var byWindow = now + InviteWindow;
            var byDeadline = startTime - BookingSettlementService.LfgFillDeadline;
            return byWindow < byDeadline ? byWindow : byDeadline;
        }

        private static string? NormalizePayMode(string? mode)
        {
            if (string.IsNullOrWhiteSpace(mode)) return PayModeSelf;
            // Chấp nhận thêm tên cũ phía client: ME = trả hộ cả nhóm, SPLIT = mỗi người tự trả
            var m = mode.Trim().ToUpperInvariant();
            return m switch { "ME" => PayModePayer, "SPLIT" => PayModeSelf, PayModeSelf or PayModePayer => m, _ => null };
        }

        private static string BuildJoinMessage(LfgCard card, int friends, string payMode, DateTimeOffset expires)
        {
            if (friends == 0)
                return $"Tham gia kèo thành công. Đã tạm giữ {card.PricePerPerson:N0} Điểm trong ví của bạn; tiền được tính vào tiền sân khi bạn check-in hoặc sau giờ chơi.";
            if (payMode == PayModePayer)
                return $"Tham gia kèo thành công cho nhóm {friends + 1} người. Đã tạm giữ {card.PricePerPerson * (friends + 1):N0} Điểm trong ví của bạn (gồm phần trả hộ {friends} người; các bạn tự thanh toán với nhau bên ngoài, hệ thống không chịu trách nhiệm phần này).";
            return $"Tham gia kèo thành công. Đã tạm giữ {card.PricePerPerson:N0} Điểm của bạn; đã giữ chỗ và gửi lời mời cho {friends} người đi cùng, mỗi người cần xác nhận và trả {card.PricePerPerson:N0} Điểm trước {VietnamTime.Format(expires)}.";
        }

        private async Task NotifyFriendsAsync(List<Guid> friendIds, string payMode, string? inviterName, LfgCard card, decimal price, DateTimeOffset expires)
        {
            foreach (var fid in friendIds)
            {
                if (payMode == PayModePayer)
                    await NotifySafelyAsync(fid, "Bạn được thêm vào kèo",
                        $"{inviterName} đã đăng ký và trả hộ suất của bạn trong kèo. Vé QR đã sẵn sàng. Các bạn tự thanh toán với nhau bên ngoài, hệ thống không chịu trách nhiệm phần này.",
                        NotificationReferenceTypes.LfgCard, card.Id);
                else
                    await NotifySafelyAsync(fid, "Bạn được mời vào kèo",
                        $"{inviterName} mời bạn vào kèo và đã giữ chỗ cho bạn. Vui lòng xác nhận và trả {price:N0} Điểm trước {VietnamTime.Format(expires)}, quá hạn suất sẽ được nhả cho người khác.",
                        NotificationReferenceTypes.LfgCard, card.Id);
            }
        }

        /// <summary>Kèo vừa đủ người: báo chủ kèo và những người đã vào (người được mời còn phải xác nhận, trả tiền trước hạn chốt)</summary>
        private async Task NotifyFilledAsync(LfgCard card, DateTimeOffset startTime)
        {
            var users = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.LfgCardId == card.Id && !p.IsDeleted && p.UserId != null && p.Status == LfgParticipantStatus.ACCEPTED)
                .Select(p => p.UserId!.Value).Distinct().ToListAsync();
            bool hasInvited = await _context.LfgParticipants.AnyAsync(p => p.LfgCardId == card.Id && !p.IsDeleted && p.Status == LfgParticipantStatus.INVITED);
            var body = $"Kèo lúc {VietnamTime.Format(startTime)} đã đủ người."
                + (hasInvited ? $" Những người được mời cần xác nhận và trả tiền trước {VietnamTime.Format(startTime - LfgRules.LockBefore)} để kèo được chốt." : " Hẹn gặp mọi người ở sân!");
            foreach (var u in users.Append(card.HostId).Distinct())
                await NotifySafelyAsync(u, "Kèo đã đủ người", body, NotificationReferenceTypes.LfgCard, card.Id);
        }

        private static void ReopenSlots(LfgCard card, int count)
        {
            // Chủ kèo đã chốt sớm và tự gánh suất trống: suất nhả ra cũng do chủ kèo gánh, kèo không mở lại
            if (card.HostAbsorbedAt != null) return;
            card.SlotsNeeded = Math.Min(card.TotalSlots, card.SlotsNeeded + count);
            if (card.Status == LfgCardStatus.FILLED && card.SlotsNeeded > 0) card.Status = LfgCardStatus.PENDING;
        }

        /// <summary>Số suất đang có người (đã vào hoặc đang được giữ chỗ)</summary>
        private Task<int> CountReservedAsync(Guid cardId) =>
            _context.LfgParticipants.CountAsync(p => p.LfgCardId == cardId && !p.IsDeleted
                && (p.Status == LfgParticipantStatus.ACCEPTED || p.Status == LfgParticipantStatus.INVITED));

        private Task<string?> NameAsync(Guid userId) => _context.Accounts.Where(a => a.Id == userId).Select(a => (string?)a.FullName).FirstOrDefaultAsync();
        private Task<List<string>> NamesAsync(List<Guid> userIds) => _context.Accounts.Where(a => userIds.Contains(a.Id)).Select(a => a.FullName).ToListAsync();

        internal static T CopySummary<T>(LfgCardSummaryResponse s) where T : LfgCardSummaryResponse, new() => new T
        {
            Id = s.Id, BookingId = s.BookingId, HostId = s.HostId, HostName = s.HostName, HostAvatarUrl = s.HostAvatarUrl,
            HostFairPlayScore = s.HostFairPlayScore, FacilityId = s.FacilityId, FacilityName = s.FacilityName,
            FacilityAddress = s.FacilityAddress, Latitude = s.Latitude, Longitude = s.Longitude, DistanceKm = s.DistanceKm,
            CourtId = s.CourtId, CourtName = s.CourtName, SportCategoryId = s.SportCategoryId, SportName = s.SportName,
            StartTime = s.StartTime, EndTime = s.EndTime, SkillLevelTag = s.SkillLevelTag, Description = s.Description,
            TotalSlots = s.TotalSlots, RemainingSlots = s.RemainingSlots, SideSize = s.SideSize, Format = s.Format,
            PricePerPerson = s.PricePerPerson, RequireApproval = s.RequireApproval, Status = s.Status, IsStarted = s.IsStarted, CreatedAt = s.CreatedAt,
            LockAt = s.LockAt, IsLocked = s.IsLocked, HostCancelUntil = s.HostCancelUntil
        };

        private static (LfgCardStatus? Status, string? Error) ParseCardStatus(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return (null, null);
            var value = status.Trim().ToUpperInvariant();
            if (value == "OPEN") return (LfgCardStatus.PENDING, null);
            return Enum.TryParse<LfgCardStatus>(value, out var parsed)
                ? (parsed, null)
                : (null, "status chỉ nhận: OPEN (hoặc PENDING), FILLED, CANCELLED.");
        }

        private static string? ValidateSearch(LfgSearchRequest r)
        {
            if (r.Lat.HasValue != r.Lng.HasValue) return "Vui lòng truyền đủ cả lat và lng.";
            if (r.Lat < -90 || r.Lat > 90 || r.Lng < -180 || r.Lng > 180) return "Tọa độ không hợp lệ.";
            if (r.RadiusKm.HasValue && !r.Lat.HasValue) return "Lọc theo bán kính cần truyền vị trí lat/lng.";
            if (r.RadiusKm.HasValue && (r.RadiusKm <= 0 || r.RadiusKm > 100)) return "Bán kính phải lớn hơn 0 và không quá 100 km.";
            if (r.MaxPricePerPerson < 0) return "Giá không được âm.";
            if (r.MinRemainingSlots.HasValue && (r.MinRemainingSlots < 1 || r.MinRemainingSlots > MaxSlots)) return $"Số suất tối thiểu phải từ 1 đến {MaxSlots}.";
            if (r.SideSize.HasValue && (r.SideSize < 1 || r.SideSize > MaxSideSize)) return $"Số người mỗi bên phải từ 1 đến {MaxSideSize}.";
            if (r.FromTime.HasValue && r.ToTime.HasValue && r.FromTime > r.ToTime) return "Thời gian bắt đầu không được lớn hơn thời gian kết thúc.";
            var sort = r.SortBy?.Trim().ToLowerInvariant();
            if (sort != null && sort is not ("soonest" or "nearest" or "price_asc" or "newest"))
                return "sortBy chỉ nhận: soonest, nearest, price_asc, newest.";
            if (sort == "nearest" && !r.Lat.HasValue) return "Sắp xếp theo khoảng cách cần truyền vị trí lat/lng.";
            return null;
        }

        private async Task NotifySafelyAsync(Guid userId, string title, string body, string? referenceType = null, Guid? referenceId = null)
        {
            // Thông báo là phụ: lỗi gửi thông báo không làm hỏng thao tác chính
            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, title, body, "LFG", referenceType, referenceId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send LFG notification failed for user {UserId}", userId);
            }
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
