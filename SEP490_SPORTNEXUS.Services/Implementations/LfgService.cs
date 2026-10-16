using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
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
    /// LFG (Looking For Group) - Ghép kèo: chủ kèo đặt sân rồi tìm thêm người chơi.
    /// Tiền: chủ kèo trả 100% tiền sân khi tạo kèo; mỗi người vào kèo trả PricePerPerson từ ví mình sang ví chủ kèo;
    /// rời kèo / bị loại / kèo bị hủy thì chủ kèo hoàn lại đúng số tiền đó.
    /// </summary>
    public class LfgService : ILfgService
    {
        /// <summary>Người chơi không được rời kèo trong khoảng này trước giờ chơi</summary>
        private const int LeaveDeadlineHours = 2;
        private const int MaxSlots = 20;

        private readonly ApplicationDbContext _context;
        private readonly ILfgCardRepository _lfgRepo;
        private readonly IWalletRepository _walletRepo;
        private readonly IBookingService _bookingService;
        private readonly INotificationService _notificationService;
        private readonly ILogger<LfgService> _logger;

        public LfgService(ApplicationDbContext context, ILfgCardRepository lfgRepo, IWalletRepository walletRepo,
            IBookingService bookingService, INotificationService notificationService, ILogger<LfgService> logger)
        {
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
            FacilityAddress = c.Booking.CourtSlot.Court.Facility.Address,
            Latitude = c.Booking.CourtSlot.Court.Facility.Location != null ? c.Booking.CourtSlot.Court.Facility.Location.Y : null,
            Longitude = c.Booking.CourtSlot.Court.Facility.Location != null ? c.Booking.CourtSlot.Court.Facility.Location.X : null,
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
            PricePerPerson = c.PricePerPerson,
            RequireApproval = c.RequireApproval,
            Status = c.Status.ToString(),
            IsStarted = c.Booking.CourtSlot.StartTime <= DateTimeOffset.UtcNow,
            CreatedAt = c.CreatedAt
        };

        // =========================================================================
        // XEM KÈO
        // =========================================================================

        public async Task<ApiResponse<PagedResponse<LfgCardSummaryResponse>?>> SearchAsync(LfgSearchRequest r)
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
                && c.Booking.CourtSlot.StartTime > now);

            if (r.CategoryId.HasValue) query = query.Where(c => c.Booking.CourtSlot.Court.CategoryId == r.CategoryId.Value);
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
            if (!string.IsNullOrWhiteSpace(r.SkillLevelTag))
            {
                var skill = $"%{r.SkillLevelTag.Trim()}%";
                query = query.Where(c => c.SkillLevelTag != null && EF.Functions.ILike(c.SkillLevelTag, skill));
            }
            if (!string.IsNullOrWhiteSpace(r.Keyword))
            {
                var kw = $"%{r.Keyword.Trim()}%";
                query = query.Where(c => EF.Functions.ILike(c.Booking.CourtSlot.Court.Facility.Name, kw)
                    || (c.Booking.CourtSlot.Court.Facility.Address != null && EF.Functions.ILike(c.Booking.CourtSlot.Court.Facility.Address, kw))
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
                foreach (var i in items.Where(i => i.Latitude.HasValue && i.Longitude.HasValue))
                    i.DistanceKm = Math.Round(HaversineKm(r.Lat!.Value, r.Lng!.Value, i.Latitude!.Value, i.Longitude!.Value), 2);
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
                .Select(c => new { c.Booking.TotalAmount, c.CancelledAt, c.CancelReason })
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
                    IsCheckedIn = p.IsCheckedIn,
                    JoinedAt = p.JoinedAt
                })
                .ToListAsync();

            bool isHost = currentUserId.HasValue && currentUserId.Value == summary.HostId;
            var detail = CopySummary<LfgCardDetailResponse>(summary);
            detail.BookingTotalAmount = extra.TotalAmount;
            detail.CancelledAt = extra.CancelledAt;
            detail.CancelReason = extra.CancelReason;
            detail.AcceptedCount = participants.Count(p => p.Status == nameof(LfgParticipantStatus.ACCEPTED));
            detail.PendingCount = participants.Count(p => p.Status == nameof(LfgParticipantStatus.PENDING));
            detail.IsHost = isHost;
            detail.MyStatus = currentUserId.HasValue ? participants.FirstOrDefault(p => p.UserId == currentUserId.Value)?.Status : null;
            // Người ngoài chỉ thấy người đã vào kèo; chủ kèo thấy cả người chờ duyệt / đã rời
            detail.Participants = isHost ? participants : participants.Where(p => p.Status == nameof(LfgParticipantStatus.ACCEPTED)).ToList();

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

        public async Task<ApiResponse<IEnumerable<LfgJoinedCardResponse>>> GetJoinedCardsAsync(Guid userId, string? status)
        {
            LfgParticipantStatus? filter = null;
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<LfgParticipantStatus>(status.Trim(), true, out var parsed))
                    return Fail<IEnumerable<LfgJoinedCardResponse>>(400, "status chỉ nhận: PENDING, ACCEPTED, REJECTED, LEFT, REMOVED, CANCELLED.");
                filter = parsed;
            }

            var rows = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.UserId == userId && !p.IsDeleted && !p.LfgCard.IsDeleted && (filter == null || p.Status == filter))
                .OrderByDescending(p => p.LfgCard.Booking.CourtSlot.StartTime)
                .Select(p => new { p.LfgCardId, p.Status, p.PaymentStatus, p.AmountPaid, p.IsCheckedIn })
                .ToListAsync();

            var cardIds = rows.Select(r => r.LfgCardId).ToList();
            var cards = await _context.LfgCards.AsNoTracking().Where(c => cardIds.Contains(c.Id)).Select(ToSummary).ToListAsync();
            var cardMap = cards.ToDictionary(c => c.Id);

            var items = rows.Where(r => cardMap.ContainsKey(r.LfgCardId)).Select(r =>
            {
                var item = CopySummary<LfgJoinedCardResponse>(cardMap[r.LfgCardId]);
                item.MyStatus = r.Status.ToString();
                item.MyPaymentStatus = r.PaymentStatus.ToString();
                item.MyAmountPaid = r.AmountPaid;
                item.MyIsCheckedIn = r.IsCheckedIn;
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
            if (request.SlotsNeeded < 1 || request.SlotsNeeded > MaxSlots)
                return Fail<LfgCardDetailResponse?>(400, $"Số người cần tìm phải từ 1 đến {MaxSlots}.");

            var slot = await _context.CourtSlots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.CourtSlotId);
            if (slot == null) return Fail<LfgCardDetailResponse?>(404, "Không tìm thấy ca sân.");

            // Mặc định chia đều tiền sân cho (người cần tìm + chủ kèo), làm tròn xuống để chủ kèo không thu vượt tiền sân
            decimal price = request.PricePerPerson ?? Math.Floor(slot.Price / (request.SlotsNeeded + 1));
            if (price < 0) return Fail<LfgCardDetailResponse?>(400, "Giá mỗi người không được âm.");
            if (price * request.SlotsNeeded > slot.Price)
                return Fail<LfgCardDetailResponse?>(400, $"Tổng tiền thu từ người tham gia ({price * request.SlotsNeeded:N0}đ) không được vượt quá tiền sân ({slot.Price:N0}đ).");

            // Đặt sân (trừ 100% tiền sân từ ví chủ kèo) bằng luồng đặt sân chuẩn
            var bookingRes = await _bookingService.CreateBookingAsync(hostId, new CreateBookingRequest { CourtSlotId = request.CourtSlotId, NumberOfSlots = 1 });
            if (bookingRes.StatusCode != 201)
                return Fail<LfgCardDetailResponse?>(bookingRes.StatusCode, bookingRes.Message);

            var bookingId = (Guid)bookingRes.Data!.GetType().GetProperty("id")!.GetValue(bookingRes.Data)!;

            var card = new LfgCard
            {
                Id = Guid.NewGuid(),
                HostId = hostId,
                BookingId = bookingId,
                TotalSlots = request.SlotsNeeded,
                SlotsNeeded = request.SlotsNeeded,
                PricePerPerson = price,
                SkillLevelTag = string.IsNullOrWhiteSpace(request.SkillLevelTag) ? null : request.SkillLevelTag.Trim(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                RequireApproval = request.RequireApproval,
                Status = LfgCardStatus.PENDING,
                CreatedAt = DateTimeOffset.UtcNow
            };
            _context.LfgCards.Add(card);
            await _context.SaveChangesAsync();

            var res = await GetDetailAsync(card.Id, hostId);
            res.StatusCode = 201;
            res.Message = $"Tạo kèo thành công. Đã thanh toán tiền sân {slot.Price:N0}đ; mỗi người tham gia trả {price:N0}đ.";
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
            if (request.TotalSlots == null && request.SkillLevelTag == null && request.Description == null && request.RequireApproval == null)
                return Fail<LfgCardDetailResponse?>(400, "Vui lòng nhập thông tin cần sửa.");

            if (request.TotalSlots.HasValue)
            {
                int accepted = await CountAcceptedAsync(cardId);
                if (request.TotalSlots.Value < accepted)
                    return Fail<LfgCardDetailResponse?>(400, $"Kèo đã có {accepted} người tham gia, không thể giảm xuống {request.TotalSlots.Value}.");
                if (card.PricePerPerson * request.TotalSlots.Value > card.Booking.TotalAmount)
                    return Fail<LfgCardDetailResponse?>(400, "Tổng tiền thu từ người tham gia sẽ vượt quá tiền sân.");

                card.TotalSlots = request.TotalSlots.Value;
                card.SlotsNeeded = card.TotalSlots - accepted;
                card.Status = card.SlotsNeeded == 0 ? LfgCardStatus.FILLED : LfgCardStatus.PENDING;
            }
            if (request.SkillLevelTag != null) card.SkillLevelTag = string.IsNullOrWhiteSpace(request.SkillLevelTag) ? null : request.SkillLevelTag.Trim();
            if (request.Description != null) card.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            if (request.RequireApproval.HasValue) card.RequireApproval = request.RequireApproval.Value;
            await _context.SaveChangesAsync();

            var res = await GetDetailAsync(cardId, hostId);
            res.Message = "Cập nhật kèo thành công.";
            return res;
        }

        public async Task<ApiResponse<object?>> CancelAsync(Guid hostId, Guid cardId, CancelLfgRequest? request)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.HostId != hostId) return Fail<object?>(403, "Chỉ chủ kèo mới có quyền hủy kèo.");
                if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy trước đó.");

                var booking = await _context.Bookings.Include(b => b.CourtSlot).FirstAsync(b => b.Id == card.BookingId);
                if (booking.Status == BookingStatus.CHECKED_IN || booking.CourtSlot.StartTime <= DateTimeOffset.UtcNow)
                    return Fail<object?>(400, "Kèo đã tới giờ chơi hoặc đã check-in, không thể hủy.");

                var participants = await _context.LfgParticipants
                    .Where(p => p.LfgCardId == cardId && !p.IsDeleted && (p.Status == LfgParticipantStatus.ACCEPTED || p.Status == LfgParticipantStatus.PENDING))
                    .ToListAsync();
                var paid = participants.Where(p => p.Status == LfgParticipantStatus.ACCEPTED && p.PaymentStatus == PaymentStatus.PAID && p.AmountPaid > 0).ToList();

                // Chủ kèo hủy -> hoàn 100% cho người tham gia từ ví chủ kèo (tiền họ đã chuyển cho chủ kèo)
                var hostWallet = await _walletRepo.GetOrCreateWalletAsync(hostId);
                decimal totalRefund = paid.Sum(p => p.AmountPaid);
                if (hostWallet.Balance < totalRefund)
                    return Fail<object?>(400, $"Số dư ví không đủ để hoàn tiền cho người tham gia (cần {totalRefund:N0}đ, hiện có {hostWallet.Balance:N0}đ). Vui lòng nạp thêm tiền.");

                var reason = string.IsNullOrWhiteSpace(request?.Reason) ? "Chủ kèo hủy kèo" : request!.Reason!.Trim();
                card.Status = LfgCardStatus.CANCELLED;
                card.CancelledAt = DateTimeOffset.UtcNow;
                card.CancelReason = reason;
                await _context.SaveChangesAsync();

                // Hủy booking theo chính sách đặt sân (dùng chung transaction hiện tại)
                var cancelRes = await _bookingService.CancelBookingAsync(card.BookingId, hostId, new CancelBookingRequest { Reason = $"Hủy kèo LFG: {reason}" });
                if (cancelRes.StatusCode != 200)
                {
                    await tx.RollbackAsync();
                    return Fail<object?>(cancelRes.StatusCode, "Không thể hủy đặt sân của kèo: " + cancelRes.Message);
                }

                foreach (var p in paid)
                {
                    var refundError = await RefundToParticipantAsync(p, card.Id, hostWallet);
                    if (refundError != null)
                    {
                        await tx.RollbackAsync();
                        return Fail<object?>(400, refundError);
                    }
                }
                foreach (var p in participants)
                {
                    p.Status = LfgParticipantStatus.CANCELLED;
                    p.RespondedAt = DateTimeOffset.UtcNow;
                }
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                foreach (var p in participants.Where(p => p.UserId.HasValue))
                    await NotifySafelyAsync(p.UserId!.Value, "Kèo đã bị hủy",
                        $"Kèo bạn tham gia đã bị chủ kèo hủy. Lý do: {reason}." + (p.AmountPaid > 0 && p.PaymentStatus == PaymentStatus.REFUNDED ? $" Bạn được hoàn {p.AmountPaid:N0}đ." : ""));

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đã hủy kèo và hoàn {totalRefund:N0}đ cho {paid.Count} người tham gia. {cancelRes.Message}",
                    Data = new { lfgCardId = card.Id, refundedParticipants = paid.Count, totalRefundedToParticipants = totalRefund, booking = cancelRes.Data }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Cancel LFG {CardId} failed", cardId);
                return Fail<object?>(500, "Hủy kèo thất bại, vui lòng thử lại sau.");
            }
        }

        // =========================================================================
        // NGƯỜI CHƠI: NHẬN SUẤT / RỜI KÈO / VÉ QR
        // =========================================================================

        public async Task<ApiResponse<object?>> ClaimSlotAsync(Guid userId, Guid cardId)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Khóa dòng kèo để tránh 2 người cùng nhận suất cuối
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.HostId == userId) return Fail<object?>(400, "Bạn là chủ kèo, không thể tự nhận suất.");
                if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy.");
                if (card.Status == LfgCardStatus.FILLED || card.SlotsNeeded <= 0) return Fail<object?>(400, "Kèo đã đủ người.");

                var booking = await _context.Bookings.Include(b => b.CourtSlot).FirstAsync(b => b.Id == card.BookingId);
                if (booking.Status == BookingStatus.CANCELLED) return Fail<object?>(400, "Đặt sân của kèo đã bị hủy.");
                if (booking.CourtSlot.StartTime <= DateTimeOffset.UtcNow) return Fail<object?>(400, "Kèo đã tới giờ chơi, không thể tham gia.");

                var userActive = await _context.Accounts.AnyAsync(a => a.Id == userId && a.IsActive && !a.IsDeleted);
                if (!userActive) return Fail<object?>(403, "Tài khoản của bạn đang bị khóa.");

                var existing = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == userId && !p.IsDeleted);
                if (existing?.Status == LfgParticipantStatus.ACCEPTED) return Fail<object?>(409, "Bạn đã tham gia kèo này.");
                if (existing?.Status == LfgParticipantStatus.PENDING) return Fail<object?>(409, "Bạn đã gửi yêu cầu tham gia, vui lòng chờ chủ kèo duyệt.");
                if (existing?.Status == LfgParticipantStatus.REMOVED) return Fail<object?>(403, "Bạn đã bị chủ kèo loại khỏi kèo này.");

                // Dùng lại bản ghi cũ (đã rời / bị từ chối / đã hủy) nếu có
                var participant = existing ?? new LfgParticipant { Id = Guid.NewGuid(), LfgCardId = cardId, UserId = userId };
                participant.JoinedAt = DateTimeOffset.UtcNow;
                participant.RespondedAt = null;
                participant.AmountPaid = 0;
                participant.PaymentStatus = PaymentStatus.PENDING;
                participant.QrCode = null;
                participant.IsCheckedIn = false;
                if (existing == null) _context.LfgParticipants.Add(participant);

                string message;
                if (card.RequireApproval)
                {
                    participant.Status = LfgParticipantStatus.PENDING;
                    message = "Đã gửi yêu cầu tham gia, vui lòng chờ chủ kèo duyệt. Bạn chỉ bị trừ tiền khi được duyệt.";
                }
                else
                {
                    var payError = await ChargeParticipantAsync(card, participant, userId);
                    if (payError != null)
                    {
                        await tx.RollbackAsync();
                        return Fail<object?>(400, payError);
                    }
                    message = $"Tham gia kèo thành công. Đã thanh toán {card.PricePerPerson:N0}đ cho chủ kèo.";
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var userName = await _context.Accounts.Where(a => a.Id == userId).Select(a => a.FullName).FirstOrDefaultAsync();
                await NotifySafelyAsync(card.HostId,
                    card.RequireApproval ? "Có người xin vào kèo" : "Có người vào kèo",
                    card.RequireApproval ? $"{userName} muốn tham gia kèo của bạn, vui lòng duyệt." : $"{userName} đã tham gia kèo của bạn.");

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = message,
                    Data = new { lfgCardId = card.Id, status = participant.Status.ToString(), amountPaid = participant.AmountPaid, remainingSlots = card.SlotsNeeded }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Claim LFG {CardId} failed", cardId);
                return Fail<object?>(500, "Tham gia kèo thất bại, vui lòng thử lại sau.");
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

                var payError = await ChargeParticipantAsync(card, participant, userId);
                if (payError != null)
                {
                    await tx.RollbackAsync();
                    return Fail<object?>(400, "Không thể duyệt vì người chơi không đủ tiền. " + payError);
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                await NotifySafelyAsync(userId, "Bạn đã được duyệt vào kèo", $"Chủ kèo đã duyệt bạn. Đã thanh toán {card.PricePerPerson:N0}đ, vé QR đã sẵn sàng.");
                return new ApiResponse<object?> { StatusCode = 200, Message = "Đã duyệt người chơi vào kèo.", Data = new { remainingSlots = card.SlotsNeeded } };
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

            participant.Status = LfgParticipantStatus.REJECTED;
            participant.RespondedAt = DateTimeOffset.UtcNow;
            await _context.SaveChangesAsync();

            await NotifySafelyAsync(userId, "Yêu cầu vào kèo bị từ chối", "Chủ kèo đã từ chối yêu cầu tham gia của bạn.");
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã từ chối yêu cầu tham gia." };
        }

        public async Task<ApiResponse<object?>> LeaveAsync(Guid userId, Guid cardId)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.HostId == userId) return Fail<object?>(400, "Chủ kèo không thể rời kèo. Hãy hủy kèo nếu không chơi nữa.");

                var participant = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == userId && !p.IsDeleted);
                if (participant == null || (participant.Status != LfgParticipantStatus.ACCEPTED && participant.Status != LfgParticipantStatus.PENDING))
                    return Fail<object?>(404, "Bạn không tham gia kèo này.");

                // Rút yêu cầu đang chờ duyệt: chưa trừ tiền nên không cần hoàn
                if (participant.Status == LfgParticipantStatus.PENDING)
                {
                    participant.Status = LfgParticipantStatus.CANCELLED;
                    participant.RespondedAt = DateTimeOffset.UtcNow;
                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Đã hủy yêu cầu tham gia kèo." };
                }

                if (participant.IsCheckedIn) return Fail<object?>(400, "Bạn đã check-in, không thể rời kèo.");
                var startTime = await _context.Bookings.Where(b => b.Id == card.BookingId).Select(b => b.CourtSlot.StartTime).FirstAsync();
                if (startTime - DateTimeOffset.UtcNow < TimeSpan.FromHours(LeaveDeadlineHours))
                    return Fail<object?>(400, $"Không thể rời kèo trong vòng {LeaveDeadlineHours} tiếng trước giờ chơi.");

                var refundError = await RefundToParticipantAsync(participant, card.Id, hostId: card.HostId);
                if (refundError != null)
                {
                    await tx.RollbackAsync();
                    return Fail<object?>(400, refundError);
                }

                participant.Status = LfgParticipantStatus.LEFT;
                participant.RespondedAt = DateTimeOffset.UtcNow;
                ReopenSlot(card);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var userName = await _context.Accounts.Where(a => a.Id == userId).Select(a => a.FullName).FirstOrDefaultAsync();
                await NotifySafelyAsync(card.HostId, "Có người rời kèo", $"{userName} đã rời kèo của bạn. Kèo được mở lại 1 suất.");
                return new ApiResponse<object?> { StatusCode = 200, Message = $"Đã rời kèo và được hoàn {participant.AmountPaid:N0}đ." };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Leave LFG {CardId} failed", cardId);
                return Fail<object?>(500, "Rời kèo thất bại, vui lòng thử lại sau.");
            }
        }

        public async Task<ApiResponse<object?>> RemoveParticipantAsync(Guid hostId, Guid cardId, Guid userId)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var card = await _lfgRepo.GetLfgCardForUpdateAsync(cardId);
                if (card == null || card.IsDeleted) return Fail<object?>(404, "Không tìm thấy kèo.");
                if (card.HostId != hostId) return Fail<object?>(403, "Chỉ chủ kèo mới có quyền loại người chơi.");
                if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy.");

                var participant = await _context.LfgParticipants.FirstOrDefaultAsync(p => p.LfgCardId == cardId && p.UserId == userId && !p.IsDeleted);
                if (participant == null || participant.Status != LfgParticipantStatus.ACCEPTED)
                    return Fail<object?>(404, "Người này không có trong kèo. Với yêu cầu đang chờ, hãy dùng chức năng từ chối.");
                if (participant.IsCheckedIn) return Fail<object?>(400, "Người chơi đã check-in, không thể loại.");

                var startTime = await _context.Bookings.Where(b => b.Id == card.BookingId).Select(b => b.CourtSlot.StartTime).FirstAsync();
                if (startTime <= DateTimeOffset.UtcNow) return Fail<object?>(400, "Kèo đã tới giờ chơi, không thể loại người chơi.");

                // Chủ kèo chủ động loại -> hoàn 100% tiền người chơi đã trả
                var refundError = await RefundToParticipantAsync(participant, card.Id, hostId: hostId);
                if (refundError != null)
                {
                    await tx.RollbackAsync();
                    return Fail<object?>(400, refundError);
                }

                participant.Status = LfgParticipantStatus.REMOVED;
                participant.RespondedAt = DateTimeOffset.UtcNow;
                ReopenSlot(card);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                await NotifySafelyAsync(userId, "Bạn đã bị loại khỏi kèo", $"Chủ kèo đã loại bạn khỏi kèo. Bạn được hoàn {participant.AmountPaid:N0}đ.");
                return new ApiResponse<object?> { StatusCode = 200, Message = $"Đã loại người chơi và hoàn {participant.AmountPaid:N0}đ." };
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
            if (participant == null || participant.Status != LfgParticipantStatus.ACCEPTED || participant.QrCode == null)
                return Fail<LfgQrTicketResponse?>(403, "Bạn chưa được vào kèo này nên chưa có vé.");

            return new ApiResponse<LfgQrTicketResponse?>
            {
                StatusCode = 200,
                Message = "Success",
                Data = new LfgQrTicketResponse
                {
                    LfgCardId = cardId,
                    QrCode = participant.QrCode,
                    FacilityName = card.FacilityName,
                    CourtName = card.CourtName,
                    StartTime = card.StartTime,
                    EndTime = card.EndTime,
                    IsCheckedIn = participant.IsCheckedIn
                }
            };
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        /// <summary>Trừ PricePerPerson từ ví người chơi sang ví chủ kèo, cấp vé QR và giảm số suất còn lại</summary>
        private async Task<string?> ChargeParticipantAsync(LfgCard card, LfgParticipant participant, Guid userId)
        {
            if (card.PricePerPerson > 0)
            {
                var userWallet = await _walletRepo.GetOrCreateWalletAsync(userId);
                if (userWallet.Balance < card.PricePerPerson)
                    return $"Số dư ví không đủ (cần {card.PricePerPerson:N0}đ, hiện có {userWallet.Balance:N0}đ).";

                var hostWallet = await _walletRepo.GetOrCreateWalletAsync(card.HostId);
                userWallet.Balance -= card.PricePerPerson;
                hostWallet.Balance += card.PricePerPerson;
                _context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = userWallet.Id, Type = TransactionType.PAYOUT, Amount = card.PricePerPerson, Status = "LFG_JOIN", ReferenceId = card.Id });
                _context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.DEPOSIT, Amount = card.PricePerPerson, Status = "LFG_JOIN", ReferenceId = card.Id });
            }

            participant.Status = LfgParticipantStatus.ACCEPTED;
            participant.PaymentStatus = PaymentStatus.PAID;
            participant.AmountPaid = card.PricePerPerson;
            participant.RespondedAt = DateTimeOffset.UtcNow;
            participant.QrCode = $"LFG_{card.Id}_{userId}";

            card.SlotsNeeded -= 1;
            if (card.SlotsNeeded <= 0)
            {
                card.SlotsNeeded = 0;
                card.Status = LfgCardStatus.FILLED;
            }
            return null;
        }

        /// <summary>Hoàn AmountPaid từ ví chủ kèo về ví người chơi</summary>
        private async Task<string?> RefundToParticipantAsync(LfgParticipant participant, Guid cardId, Wallet? hostWallet = null, Guid? hostId = null)
        {
            if (participant.PaymentStatus != PaymentStatus.PAID || participant.AmountPaid <= 0 || !participant.UserId.HasValue)
            {
                participant.QrCode = null;
                return null;
            }

            hostWallet ??= await _walletRepo.GetOrCreateWalletAsync(hostId!.Value);
            if (hostWallet.Balance < participant.AmountPaid)
                return "Ví của chủ kèo không đủ số dư để hoàn tiền lúc này, vui lòng liên hệ chủ kèo.";

            var userWallet = await _walletRepo.GetOrCreateWalletAsync(participant.UserId.Value);
            hostWallet.Balance -= participant.AmountPaid;
            userWallet.Balance += participant.AmountPaid;
            _context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.PAYOUT, Amount = participant.AmountPaid, Status = "LFG_REFUND", ReferenceId = cardId });
            _context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = userWallet.Id, Type = TransactionType.REFUND, Amount = participant.AmountPaid, Status = "LFG_REFUND", ReferenceId = cardId });

            participant.PaymentStatus = PaymentStatus.REFUNDED;
            participant.QrCode = null; // vé hết hiệu lực
            return null;
        }

        private static void ReopenSlot(LfgCard card)
        {
            card.SlotsNeeded = Math.Min(card.TotalSlots, card.SlotsNeeded + 1);
            if (card.Status == LfgCardStatus.FILLED) card.Status = LfgCardStatus.PENDING;
        }

        private Task<int> CountAcceptedAsync(Guid cardId) =>
            _context.LfgParticipants.CountAsync(p => p.LfgCardId == cardId && !p.IsDeleted && p.Status == LfgParticipantStatus.ACCEPTED);

        internal static T CopySummary<T>(LfgCardSummaryResponse s) where T : LfgCardSummaryResponse, new() => new T
        {
            Id = s.Id, BookingId = s.BookingId, HostId = s.HostId, HostName = s.HostName, HostAvatarUrl = s.HostAvatarUrl,
            HostFairPlayScore = s.HostFairPlayScore, FacilityId = s.FacilityId, FacilityName = s.FacilityName,
            FacilityAddress = s.FacilityAddress, Latitude = s.Latitude, Longitude = s.Longitude, DistanceKm = s.DistanceKm,
            CourtId = s.CourtId, CourtName = s.CourtName, SportCategoryId = s.SportCategoryId, SportName = s.SportName,
            StartTime = s.StartTime, EndTime = s.EndTime, SkillLevelTag = s.SkillLevelTag, Description = s.Description,
            TotalSlots = s.TotalSlots, RemainingSlots = s.RemainingSlots, PricePerPerson = s.PricePerPerson,
            RequireApproval = s.RequireApproval, Status = s.Status, IsStarted = s.IsStarted, CreatedAt = s.CreatedAt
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
            if (r.FromTime.HasValue && r.ToTime.HasValue && r.FromTime > r.ToTime) return "Thời gian bắt đầu không được lớn hơn thời gian kết thúc.";
            var sort = r.SortBy?.Trim().ToLowerInvariant();
            if (sort != null && sort is not ("soonest" or "nearest" or "price_asc" or "newest"))
                return "sortBy chỉ nhận: soonest, nearest, price_asc, newest.";
            if (sort == "nearest" && !r.Lat.HasValue) return "Sắp xếp theo khoảng cách cần truyền vị trí lat/lng.";
            return null;
        }

        private static double HaversineKm(double lat1, double lng1, double lat2, double lng2)
        {
            const double R = 6371.0;
            double dLat = (lat2 - lat1) * Math.PI / 180;
            double dLng = (lng2 - lng1) * Math.PI / 180;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) *
                       Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
            return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }

        private async Task NotifySafelyAsync(Guid userId, string title, string body)
        {
            // Thông báo là phụ: lỗi gửi thông báo không làm hỏng thao tác chính
            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, title, body, "LFG");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send LFG notification failed for user {UserId}", userId);
            }
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
