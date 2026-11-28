using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class AdminLfgService : IAdminLfgService
    {
        private const int TopSportsCount = 5;
        // Mốc "tháng hiện tại" tính theo giờ Việt Nam
        private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly IBookingService _bookingService;
        private readonly INotificationService _notificationService;
        private readonly ILogger<AdminLfgService> _logger;

        public AdminLfgService(ApplicationDbContext context, IWalletRepository walletRepo, IBookingService bookingService,
            INotificationService notificationService, ILogger<AdminLfgService> logger)
        {
            _context = context;
            _walletRepo = walletRepo;
            _bookingService = bookingService;
            _notificationService = notificationService;
            _logger = logger;
        }

        public async Task<ApiResponse<PagedResponse<AdminLfgListItemResponse>?>> GetCardsAsync(AdminLfgFilterRequest f)
        {
            var status = (f.Status ?? "all").Trim().ToLowerInvariant();
            if (status is not ("all" or "open" or "filled" or "cancelled" or "expired"))
                return Fail<PagedResponse<AdminLfgListItemResponse>?>(400, "status chỉ nhận: all, open, filled, cancelled, expired.");
            if (f.FromDate.HasValue && f.ToDate.HasValue && f.FromDate > f.ToDate)
                return Fail<PagedResponse<AdminLfgListItemResponse>?>(400, "Ngày bắt đầu không được lớn hơn ngày kết thúc.");

            int page = f.Page < 1 ? 1 : f.Page;
            int pageSize = f.PageSize < 1 ? 20 : Math.Min(f.PageSize, 100);
            var now = DateTimeOffset.UtcNow;

            var query = _context.LfgCards.AsNoTracking().Where(c => !c.IsDeleted);
            query = status switch
            {
                "open" => query.Where(c => c.Status == LfgCardStatus.PENDING && c.Booking.CourtSlot.StartTime > now),
                "expired" => query.Where(c => c.Status == LfgCardStatus.PENDING && c.Booking.CourtSlot.StartTime <= now),
                "filled" => query.Where(c => c.Status == LfgCardStatus.FILLED),
                "cancelled" => query.Where(c => c.Status == LfgCardStatus.CANCELLED),
                _ => query
            };
            if (f.HostId.HasValue) query = query.Where(c => c.HostId == f.HostId.Value);
            if (f.FacilityId.HasValue) query = query.Where(c => c.Booking.CourtSlot.Court.FacilityId == f.FacilityId.Value);
            if (f.CategoryId.HasValue) query = query.Where(c => c.Booking.CourtSlot.Court.CategoryId == f.CategoryId.Value);
            if (f.FromDate.HasValue)
            {
                var from = f.FromDate.Value.ToUniversalTime();
                query = query.Where(c => c.Booking.CourtSlot.StartTime >= from);
            }
            if (f.ToDate.HasValue)
            {
                // Chỉ truyền ngày => lấy trọn ngày đó (PostgreSQL chỉ nhận UTC)
                var to = f.ToDate.Value.TimeOfDay == TimeSpan.Zero ? f.ToDate.Value.AddDays(1).ToUniversalTime() : f.ToDate.Value.ToUniversalTime();
                query = query.Where(c => c.Booking.CourtSlot.StartTime < to);
            }
            if (!string.IsNullOrWhiteSpace(f.Keyword))
            {
                var kw = f.Keyword.Trim();
                var pattern = $"%{kw}%";
                query = query.Where(c => EF.Functions.ILike(c.Host.FullName, pattern) || c.Host.Phone.Contains(kw)
                    || EF.Functions.ILike(c.Booking.CourtSlot.Court.Facility.Name, pattern)
                    || (c.Description != null && EF.Functions.ILike(c.Description, pattern)));
            }

            int total = await query.CountAsync();
            var pageIds = await query.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id)
                .Skip((page - 1) * pageSize).Take(pageSize).Select(c => c.Id).ToListAsync();

            var items = await BuildListItemsAsync<AdminLfgListItemResponse>(pageIds);
            return new ApiResponse<PagedResponse<AdminLfgListItemResponse>?>
            {
                StatusCode = 200,
                Message = total == 0 ? "Không có kèo nào phù hợp" : "Success",
                Data = new PagedResponse<AdminLfgListItemResponse> { Page = page, PageSize = pageSize, TotalItems = total, Items = items }
            };
        }

        public async Task<ApiResponse<AdminLfgDetailResponse?>> GetCardDetailAsync(Guid cardId)
        {
            var detail = (await BuildListItemsAsync<AdminLfgDetailResponse>(new List<Guid> { cardId })).FirstOrDefault();
            if (detail == null) return Fail<AdminLfgDetailResponse?>(404, "Không tìm thấy kèo.");

            var extra = await _context.LfgCards.AsNoTracking().Where(c => c.Id == cardId)
                .Select(c => new { c.Host.Email, c.Booking.TotalAmount })
                .FirstAsync();
            detail.HostEmail = extra.Email;
            detail.BookingTotalAmount = extra.TotalAmount;

            detail.Participants = await _context.LfgParticipants.AsNoTracking()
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
                    JoinedAt = p.JoinedAt
                })
                .ToListAsync();

            // Giao dịch của đơn đặt sân (ReferenceId = BookingId) và của kèo (ReferenceId = CardId)
            var bookingId = detail.BookingId;
            detail.Transactions = await _context.Transactions.AsNoTracking()
                .Where(t => t.ReferenceId == cardId || t.ReferenceId == bookingId)
                .OrderBy(t => t.CreatedAt)
                .Select(t => new AdminLfgTransactionResponse
                {
                    Id = t.Id,
                    UserId = t.Wallet.UserId,
                    UserName = t.Wallet.User.FullName,
                    Type = t.Type.ToString(),
                    Amount = t.Amount,
                    Status = t.Status,
                    Source = t.ReferenceId == cardId ? "LFG" : "BOOKING",
                    CreatedAt = t.CreatedAt
                })
                .ToListAsync();

            return new ApiResponse<AdminLfgDetailResponse?> { StatusCode = 200, Message = "Success", Data = detail };
        }

        public async Task<ApiResponse<AdminLfgStatisticsResponse?>> GetStatisticsAsync()
        {
            var now = DateTimeOffset.UtcNow;
            var nowVn = now.ToOffset(VietnamOffset);
            var monthStartUtc = new DateTimeOffset(nowVn.Year, nowVn.Month, 1, 0, 0, 0, VietnamOffset).ToUniversalTime();

            var cards = _context.LfgCards.AsNoTracking().Where(c => !c.IsDeleted);
            int total = await cards.CountAsync();
            int filled = await cards.CountAsync(c => c.Status == LfgCardStatus.FILLED);
            int cancelled = await cards.CountAsync(c => c.Status == LfgCardStatus.CANCELLED);
            int open = await cards.CountAsync(c => c.Status == LfgCardStatus.PENDING && c.Booking.CourtSlot.StartTime > now);
            int expired = await cards.CountAsync(c => c.Status == LfgCardStatus.PENDING && c.Booking.CourtSlot.StartTime <= now);
            int newThisMonth = await cards.CountAsync(c => c.CreatedAt >= monthStartUtc);

            var active = cards.Where(c => c.Status != LfgCardStatus.CANCELLED);
            int totalSlots = await active.SumAsync(c => (int?)c.TotalSlots) ?? 0;
            int filledSlots = await active.SumAsync(c => (int?)(c.TotalSlots - c.SlotsNeeded)) ?? 0;

            var paid = _context.LfgParticipants.AsNoTracking()
                .Where(p => !p.IsDeleted && !p.LfgCard.IsDeleted && p.Status == LfgParticipantStatus.ACCEPTED);
            int activeParticipants = await paid.CountAsync();
            decimal totalHeld = await paid.Where(p => p.PaymentStatus == PaymentStatus.HELD).SumAsync(p => (decimal?)p.AmountPaid) ?? 0m;
            decimal totalReleased = await paid.Where(p => p.PaymentStatus == PaymentStatus.RELEASED || p.PaymentStatus == PaymentStatus.PAID)
                .SumAsync(p => (decimal?)p.AmountPaid) ?? 0m;

            var topSports = await cards
                .GroupBy(c => new { c.Booking.CourtSlot.Court.CategoryId, c.Booking.CourtSlot.Court.Category.Name })
                .Select(g => new LfgSportStatisticsItem
                {
                    SportCategoryId = g.Key.CategoryId,
                    SportName = g.Key.Name,
                    CardCount = g.Count(),
                    FilledCount = g.Count(c => c.Status == LfgCardStatus.FILLED)
                })
                .OrderByDescending(s => s.CardCount)
                .Take(TopSportsCount)
                .ToListAsync();

            int notCancelled = total - cancelled;
            var data = new AdminLfgStatisticsResponse
            {
                TotalCards = total,
                OpenCards = open,
                FilledCards = filled,
                CancelledCards = cancelled,
                ExpiredCards = expired,
                FillRate = notCancelled == 0 ? 0 : Math.Round(filled * 100.0 / notCancelled, 1),
                SlotFillRate = totalSlots == 0 ? 0 : Math.Round(filledSlots * 100.0 / totalSlots, 1),
                ActiveParticipants = activeParticipants,
                TotalCollected = totalHeld + totalReleased,
                TotalHeld = totalHeld,
                TotalReleased = totalReleased,
                NewCardsThisMonth = newThisMonth,
                TopSports = topSports
            };
            return new ApiResponse<AdminLfgStatisticsResponse?> { StatusCode = 200, Message = "Success", Data = data };
        }

        public async Task<ApiResponse<object?>> CancelCardAsync(Guid adminId, Guid cardId, AdminCancelLfgRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Reason))
                return Fail<object?>(400, "Vui lòng nhập lý do hủy kèo.");
            if (request!.BookingRefundPercentage < 0 || request.BookingRefundPercentage > 100)
                return Fail<object?>(400, "Tỷ lệ hoàn tiền phải từ 0 đến 100.");

            var reason = request.Reason.Trim();
            var card = await _context.LfgCards.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cardId && !c.IsDeleted);
            if (card == null) return Fail<object?>(404, "Không tìm thấy kèo.");
            if (card.Status == LfgCardStatus.CANCELLED) return Fail<object?>(400, "Kèo đã bị hủy trước đó.");

            if (request.CancelBooking)
            {
                // Hủy đơn đặt sân qua luồng Admin chuẩn: luồng đó tự hủy kèo, hoàn 100% cho người tham gia và gửi thông báo
                var bookingRes = await _bookingService.AdminCancelBookingAsync(adminId, card.BookingId, new AdminCancelBookingRequest
                {
                    Reason = reason,
                    ReasonTag = "Kèo LFG vi phạm",
                    RefundPercentage = request.BookingRefundPercentage,
                    LockSlotAfterCancel = false
                });
                if (bookingRes.StatusCode != 200)
                    return Fail<object?>(bookingRes.StatusCode, "Không thể hủy đơn đặt sân của kèo: " + bookingRes.Message);

                return new ApiResponse<object?> { StatusCode = 200, Message = "Đã hủy kèo và đơn đặt sân. " + bookingRes.Message, Data = bookingRes.Data };
            }

            // Chỉ hủy kèo sau giờ chơi: người đã chơi vẫn được hoàn và trừ ví chủ kèo, phải xác nhận Force
            var startTime = await _context.Bookings.AsNoTracking().Where(b => b.Id == card.BookingId).Select(b => b.CourtSlot.StartTime).FirstAsync();
            if (startTime <= DateTimeOffset.UtcNow && !request.Force)
                return Fail<object?>(400, "Kèo đã tới giờ chơi. Hủy kèo lúc này vẫn hoàn 100% cho người đã chơi và trừ phần đã vào tiền sân từ ví chủ kèo; "
                    + "nên xử lý qua khiếu nại. Nếu vẫn muốn hủy, gửi lại với force = true.");

            // Chỉ hủy kèo: chủ kèo vẫn giữ sân, người tham gia được mở khóa 100% tiền đang tạm giữ
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var tracked = await _context.LfgCards.FromSqlInterpolated($"SELECT * FROM \"LfgCards\" WHERE \"Id\" = {cardId} FOR UPDATE").FirstAsync();
                var result = await LfgCancellationHelper.CancelAsync(_context, _walletRepo, _logger, tracked, $"Admin hủy kèo vi phạm: {reason}");
                if (result == null)
                {
                    await tx.RollbackAsync();
                    return Fail<object?>(400, "Kèo đã bị hủy trước đó.");
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                await LfgCancellationHelper.NotifyAsync(_notificationService, _logger, result, "Quản trị viên", reason, bookingCancelled: false);

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đã hủy kèo, hoàn {result.TotalRefunded:N0} Điểm cho {result.RefundedCount} người tham gia. Đơn đặt sân của chủ kèo được giữ nguyên."
                        + (result.ChargedFromHost > 0 ? $" Trong đó {result.ChargedFromHost:N0} Điểm trừ từ ví chủ kèo." : ""),
                    Data = new { lfgCardId = cardId, refundedParticipants = result.RefundedCount, totalRefunded = result.TotalRefunded, chargedFromHost = result.ChargedFromHost, bookingCancelled = false }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Admin cancel LFG {CardId} failed", cardId);
                return Fail<object?>(500, "Hủy kèo thất bại, vui lòng thử lại sau.");
            }
        }

        /// <summary>Ghép thông tin kèo (ToSummary) với các số liệu quản trị, giữ đúng thứ tự cardIds</summary>
        private async Task<List<T>> BuildListItemsAsync<T>(List<Guid> cardIds) where T : AdminLfgListItemResponse, new()
        {
            if (cardIds.Count == 0) return new List<T>();
            var now = DateTimeOffset.UtcNow;

            var summaries = await _context.LfgCards.AsNoTracking()
                .Where(c => cardIds.Contains(c.Id) && !c.IsDeleted)
                .Select(LfgService.ToSummary)
                .ToListAsync();
            var extras = await _context.LfgCards.AsNoTracking()
                .Where(c => cardIds.Contains(c.Id))
                .Select(c => new
                {
                    c.Id,
                    c.Host.Phone,
                    Accepted = c.Participants.Count(p => !p.IsDeleted && p.Status == LfgParticipantStatus.ACCEPTED),
                    Pending = c.Participants.Count(p => !p.IsDeleted && p.Status == LfgParticipantStatus.PENDING),
                    Held = c.Participants.Where(p => !p.IsDeleted && p.PaymentStatus == PaymentStatus.HELD).Sum(p => (decimal?)p.AmountPaid) ?? 0m,
                    Released = c.Participants.Where(p => !p.IsDeleted && (p.PaymentStatus == PaymentStatus.RELEASED || p.PaymentStatus == PaymentStatus.PAID))
                        .Sum(p => (decimal?)p.AmountPaid) ?? 0m,
                    BookingStatus = c.Booking.Status.ToString(),
                    Expired = c.Status == LfgCardStatus.PENDING && c.Booking.CourtSlot.StartTime <= now,
                    c.CancelledAt,
                    c.CancelReason
                })
                .ToDictionaryAsync(x => x.Id);

            var map = summaries.ToDictionary(s => s.Id);
            return cardIds.Where(map.ContainsKey).Select(id =>
            {
                var item = LfgService.CopySummary<T>(map[id]);
                var e = extras[id];
                item.HostPhone = e.Phone;
                item.AcceptedCount = e.Accepted;
                item.PendingCount = e.Pending;
                item.HeldAmount = e.Held;
                item.ReleasedAmount = e.Released;
                item.TotalCollected = e.Held + e.Released;
                item.BookingStatus = e.BookingStatus;
                item.IsExpired = e.Expired;
                item.CancelledAt = e.CancelledAt;
                item.CancelReason = e.CancelReason;
                return item;
            }).ToList();
        }

        private static ApiResponse<T> Fail<T>(int statusCode, string message) => new() { StatusCode = statusCode, Message = message, Data = default };
    }
}
