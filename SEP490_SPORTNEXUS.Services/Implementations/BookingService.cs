using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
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
    public class BookingService : IBookingService
    {
        private readonly ApplicationDbContext _context;
        private readonly ICourtSlotRepository _slotRepo;
        private readonly IWalletRepository _walletRepo;
        private readonly INotificationService _notificationService;
        private readonly ILogger<BookingService> _logger;
        private readonly IConfiguration _configuration;
        private readonly IEmailSender _emailSender;
        private readonly IVoucherService _voucherService;

        public BookingService(ApplicationDbContext context, ICourtSlotRepository slotRepo, IWalletRepository walletRepo, INotificationService notificationService, ILogger<BookingService> logger, IConfiguration configuration, IEmailSender emailSender, IVoucherService voucherService)
        {
            _emailSender = emailSender;
            _configuration = configuration;
            _context = context;
            _slotRepo = slotRepo;
            _walletRepo = walletRepo;
            _notificationService = notificationService;
            _logger = logger;
            _voucherService = voucherService;
        }

        private async Task<(List<Guid>? SlotIds, ApiResponse<object?>? Error)> ResolveTargetSlotIdsAsync(
            Guid? courtSlotId,
            List<Guid>? courtSlotIds,
            int numberOfSlots)
        {
            int effectiveSlots = numberOfSlots <= 0 ? 1 : numberOfSlots;
            if (effectiveSlots > MaxSlotsPerOrder)
            {
                return (null, new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = $"Số lượng ca liên tiếp tối đa trong 1 lần đặt là {MaxSlotsPerOrder} ca",
                    Data = null
                });
            }

            var seedSlotIds = new List<Guid>();
            if (courtSlotId.HasValue && courtSlotId.Value != Guid.Empty)
            {
                seedSlotIds.Add(courtSlotId.Value);
            }
            if (courtSlotIds != null && courtSlotIds.Count > 0)
            {
                seedSlotIds.AddRange(courtSlotIds.Where(id => id != Guid.Empty));
            }
            seedSlotIds = seedSlotIds.Distinct().ToList();

            if (seedSlotIds.Count == 0)
            {
                return (null, new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Vui lòng chọn ít nhất 1 ca sân (courtSlotId hoặc courtSlotIds)",
                    Data = null
                });
            }

            var targetSlotIds = new List<Guid>();
            foreach (var seedId in seedSlotIds)
            {
                if (effectiveSlots > 1)
                {
                    var seedSlot = await _context.CourtSlots
                        .AsNoTracking()
                        .FirstOrDefaultAsync(s => s.Id == seedId && !s.IsDeleted);

                    if (seedSlot == null)
                    {
                        return (null, new ApiResponse<object?>
                        {
                            StatusCode = 404,
                            Message = $"Không tìm thấy ca sân ({seedId})",
                            Data = null
                        });
                    }

                    var consecutiveSlots = await _context.CourtSlots
                        .AsNoTracking()
                        .Where(s => s.CourtId == seedSlot.CourtId && !s.IsDeleted && s.StartTime >= seedSlot.StartTime)
                        .OrderBy(s => s.StartTime)
                        .Take(effectiveSlots)
                        .ToListAsync();

                    if (consecutiveSlots.Count < effectiveSlots)
                    {
                        return (null, new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = $"Không đủ {effectiveSlots} ca liên tiếp từ khung giờ {VietnamTime.Format(seedSlot.StartTime)} (chỉ còn {consecutiveSlots.Count} ca được tạo trên sân này)",
                            Data = null
                        });
                    }

                    for (int i = 1; i < consecutiveSlots.Count; i++)
                    {
                        if (consecutiveSlots[i].StartTime != consecutiveSlots[i - 1].EndTime)
                        {
                            return (null, new ApiResponse<object?>
                            {
                                StatusCode = 400,
                                Message = $"Các ca từ {VietnamTime.Format(seedSlot.StartTime)} không liên tiếp nhau (bị ngắt quãng giữa {VietnamTime.Format(consecutiveSlots[i - 1].EndTime, "HH:mm")} và {VietnamTime.Format(consecutiveSlots[i].StartTime, "HH:mm")})",
                                Data = null
                            });
                        }
                    }

                    targetSlotIds.AddRange(consecutiveSlots.Select(s => s.Id));
                }
                else
                {
                    targetSlotIds.Add(seedId);
                }
            }

            // Một lần đặt được nhiều sân con và nhiều ca, nhưng cùng 1 cơ sở và cùng 1 môn (khác môn phải đặt riêng)
            var places = await _context.CourtSlots.AsNoTracking().Where(s => targetSlotIds.Contains(s.Id))
                .Select(s => new { s.Court.FacilityId, s.Court.CategoryId }).Distinct().ToListAsync();
            if (places.Select(p => p.FacilityId).Distinct().Count() > 1)
                return (null, new ApiResponse<object?> { StatusCode = 400, Message = "Một lần đặt chỉ gồm các sân trong cùng 1 cơ sở.", Data = null });
            if (places.Select(p => p.CategoryId).Distinct().Count() > 1)
                return (null, new ApiResponse<object?> { StatusCode = 400, Message = "Một lần đặt chỉ gồm các sân cùng môn. Sân môn khác vui lòng đặt riêng.", Data = null });

            // Sắp xếp theo GUID cố định khi lock để tránh Deadlock khi nhiều người đặt cùng lúc
            var sortedSlotIds = targetSlotIds.Distinct().OrderBy(id => id).ToList();
            return (sortedSlotIds, null);
        }

        private static (bool IsWalkIn, string? CustomerName, string? CustomerPhone, string? Note) ParseWalkInMetadata(string? dynamicQrCode)
        {
            if (string.IsNullOrWhiteSpace(dynamicQrCode) || !dynamicQrCode.StartsWith("WALKIN|", StringComparison.OrdinalIgnoreCase))
            {
                return (false, null, null, null);
            }

            var parts = dynamicQrCode.Split('|');
            string? name = parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1]) ? parts[1] : null;
            string? phone = parts.Length >= 3 && !string.IsNullOrWhiteSpace(parts[2]) ? parts[2] : null;
            string? note = parts.Length >= 4 && !string.IsNullOrWhiteSpace(parts[3]) ? parts[3] : null;
            return (true, name, phone, note);
        }

        private record BookingNotifyInfo(Guid HostId, string HostName, Guid OwnerId, string FacilityName, string CourtName, DateTimeOffset StartTime);

        private Task<BookingNotifyInfo?> GetBookingNotifyInfoAsync(Guid bookingId) =>
            _context.Bookings.AsNoTracking()
                .Where(b => b.Id == bookingId)
                .Select(b => new BookingNotifyInfo(b.HostId, b.Host.FullName, b.CourtSlot.Court.Facility.OwnerId,
                    b.CourtSlot.Court.Facility.Name, b.CourtSlot.Court.Name, b.CourtSlot.StartTime))
                .FirstOrDefaultAsync();

        /// <summary>Chủ sân hủy đơn: mỗi người đã trả tiền được cấp 1 mã giảm giá này (hệ thống chịu), hạn dùng 30 ngày</summary>
        
        /// <summary>Chủ sân hủy đơn của khách: phạt % giá trị đơn từ ví chủ sân vào doanh thu hệ thống (dưới 48 giờ trước giờ chơi phạt nặng hơn và trừ Fair Play)</summary>
        internal static TimeSpan OwnerLateCancelWindow => RuntimeSettings.Hours(SettingKeys.OwnerLateCancelHours);
        internal static decimal OwnerLateCancelFinePercent => RuntimeSettings.Get(SettingKeys.OwnerLateCancelFinePercent);
        internal static decimal OwnerCancelFinePercent => RuntimeSettings.Get(SettingKeys.OwnerCancelFinePercent);

        private const string CourtNotBookableMessage ="Sân này hiện đang tạm ngưng nhận đặt (sân con hoặc cơ sở đang bảo trì / ngưng hoạt động)";

        internal const string OwnerCancelStartedMessage = "Ca sân đã bắt đầu, đã check-in hoặc đã kết thúc nên không thể hủy đơn. Nếu có sự cố, khách hàng gửi khiếu nại để Quản trị viên xử lý hoàn tiền.";
        internal static string WalkInSuspendedMessage => $"Cơ sở đang bị tạm ngưng do có khiếu nại quá {FacilitySuspensionRules.OwnerResponseHours} giờ chưa phản hồi nên chưa thể tạo đơn mới. Vui lòng phản hồi khiếu nại và chờ Quản trị viên phân xử.";
        internal const string SplitSingleBookingMessage = "Chia tiền chỉ áp dụng cho 1 khung giờ liền nhau trên 1 sân con. Vui lòng đặt riêng từng khung giờ để chia tiền.";
        internal const string WalkInSelfCancelMessage = "Đơn này được đặt trực tiếp tại quầy. Vui lòng liên hệ chủ sân để hủy đơn.";

        /// <summary>
        /// Khóa dòng đơn (SELECT ... FOR UPDATE) trong transaction hiện tại trước khi đọc / đổi tiền của đơn.
        /// Đơn thuộc gói định kỳ: khóa cả gói theo thứ tự Id, để 2 lần hủy các buổi khác nhau của cùng gói không deadlock.
        /// Kèo LFG gắn với đơn được khóa TRƯỚC đơn, cùng thứ tự với job hủy kèo / chuyển tiền kèo (LfgCards -> Bookings)
        /// </summary>
        private async Task LockBookingsAsync(Guid bookingId)
        {
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"LfgCards\" WHERE \"BookingId\" = {bookingId} AND NOT \"IsDeleted\" AND \"Status\" <> 'CANCELLED' ORDER BY \"Id\" FOR UPDATE");
            var groupId = await _context.Bookings.AsNoTracking().Where(b => b.Id == bookingId).Select(b => b.RecurringGroupId).FirstOrDefaultAsync();
            if (groupId.HasValue)
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"RecurringGroupId\" = {groupId.Value} ORDER BY \"Id\" FOR UPDATE");
            else
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE");
        }

        private Task<bool> IsCourtBookableAsync(Guid courtId) =>
            _context.Courts.Where(c => c.Id == courtId).Where(FacilityRules.IsBookable).AnyAsync();

        private static string PlayTime(DateTimeOffset start) => VietnamTime.Format(start);

        /// <summary>
        /// Gửi email xác nhận kèm mã vé cho người chơi đã trả tiền của các đơn (email đã xác thực).
        /// Lỗi SMTP không làm hỏng nghiệp vụ
        /// </summary>
        private async Task SendTicketEmailsAsync(IEnumerable<Guid> bookingIds)
        {
            if (!_emailSender.IsConfigured) return;
            var ids = bookingIds.ToList();
            var tickets = await _context.BookingParticipants.AsNoTracking()
                .Where(p => ids.Contains(p.BookingId) && !p.IsDeleted && p.PaymentStatus != PaymentStatus.PENDING
                    && p.User.IsEmailVerified && p.Booking.Status == BookingStatus.PAID)
                .Select(p => new
                {
                    p.User.Email, p.User.FullName, p.QrCode,
                    Facility = p.Booking.CourtSlot.Court.Facility.Name, Court = p.Booking.CourtSlot.Court.Name,
                    p.Booking.CourtSlot.StartTime, p.Booking.CourtSlot.EndTime
                })
                .ToListAsync();
            foreach (var t in tickets)
                await TicketEmail.SendAsync(_emailSender, _logger, t.Email, t.FullName, "Xác nhận đặt sân SportNexus",
                    "Đơn đặt sân của bạn đã được xác nhận:",
                    new[] { ("Sân", $"{t.Facility} - {t.Court}"), ("Thời gian", $"{PlayTime(t.StartTime)} – {VietnamTime.ToVietnam(t.EndTime):HH:mm}") },
                    t.QrCode);
        }

        /// <summary>Thông báo nhóm BOOKING trỏ tới đơn đặt sân; lỗi gửi không làm hỏng nghiệp vụ</summary>
        private async Task NotifyBookingAsync(Guid userId, string title, string body, Guid bookingId)
        {
            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, title, body, NotificationTypes.Booking, NotificationReferenceTypes.Booking, bookingId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send booking notification for {BookingId} failed for user {UserId}", bookingId, userId);
            }
        }

        public async Task<ApiResponse<ScheduleConflictResponse?>> CheckScheduleConflictsAsync(Guid userId, CreateBookingRequest request)
        {
            if (request == null) return new() { StatusCode = 400, Message = "Dữ liệu đặt sân không hợp lệ" };
            var (slotIds, error) = await ResolveTargetSlotIdsAsync(request.CourtSlotId, request.CourtSlotIds, request.NumberOfSlots);
            if (error != null) return new() { StatusCode = error.StatusCode, Message = error.Message };

            var ranges = await _context.CourtSlots.AsNoTracking().Where(s => slotIds!.Contains(s.Id))
                .Select(s => new { s.StartTime, s.EndTime }).ToListAsync();
            var conflicts = new List<ScheduleConflictItem>();
            foreach (var r in ranges)
            {
                var start = r.StartTime; var end = r.EndTime;
                // Cùng điều kiện "đang bận" với tạo kèo LFG: đơn mình đặt / góp tiền chưa hủy, kèo mình đang tham gia / chờ duyệt / được mời
                conflicts.AddRange(await _context.Bookings.AsNoTracking()
                    .Where(b => !b.IsDeleted && b.Status != BookingStatus.CANCELLED && b.CourtSlot.StartTime < end && b.CourtSlot.EndTime > start
                        && (b.HostId == userId || b.Participants.Any(p => p.UserId == userId && !p.IsDeleted && p.PaymentStatus != PaymentStatus.REFUNDED
                            && !_context.LfgCards.Any(c => c.BookingId == b.Id))))
                    .Select(b => new ScheduleConflictItem
                    {
                        Type = "BOOKING", BookingId = b.Id,
                        LfgCardId = _context.LfgCards.Where(c => c.BookingId == b.Id && !c.IsDeleted).Select(c => (Guid?)c.Id).FirstOrDefault(),
                        FacilityName = b.CourtSlot.Court.Facility.Name, CourtName = b.CourtSlot.Court.Name,
                        StartTime = b.CourtSlot.StartTime, EndTime = b.CourtSlot.EndTime, Status = b.Status.ToString()
                    }).ToListAsync());
                conflicts.AddRange(await _context.LfgParticipants.AsNoTracking()
                    .Where(p => p.UserId == userId && !p.IsDeleted && p.LfgCard.HostId != userId
                        && (p.Status == LfgParticipantStatus.ACCEPTED || p.Status == LfgParticipantStatus.PENDING || p.Status == LfgParticipantStatus.INVITED)
                        && !p.LfgCard.IsDeleted && p.LfgCard.Status != LfgCardStatus.CANCELLED
                        && p.LfgCard.Booking.CourtSlot.StartTime < end && p.LfgCard.Booking.CourtSlot.EndTime > start)
                    .Select(p => new ScheduleConflictItem
                    {
                        Type = "LFG", BookingId = p.LfgCard.BookingId, LfgCardId = p.LfgCardId,
                        FacilityName = p.LfgCard.Booking.CourtSlot.Court.Facility.Name, CourtName = p.LfgCard.Booking.CourtSlot.Court.Name,
                        StartTime = p.LfgCard.Booking.CourtSlot.StartTime, EndTime = p.LfgCard.Booking.CourtSlot.EndTime, Status = p.Status.ToString()
                    }).ToListAsync());
            }
            conflicts = conflicts.GroupBy(c => (c.Type, c.BookingId, c.LfgCardId)).Select(g => g.First()).OrderBy(c => c.StartTime).ToList();

            string? message = null;
            if (conflicts.Count > 0)
            {
                var first = conflicts[0];
                message = $"Bạn đã có suất đặt khung giờ này ({VietnamTime.Format(first.StartTime, "HH:mm")} - {VietnamTime.Format(first.EndTime, "HH:mm")} ngày {VietnamTime.Format(first.StartTime, "dd/MM/yyyy")} tại {first.FacilityName}"
                    + (conflicts.Count > 1 ? $" và {conflicts.Count - 1} lịch khác" : "") + "). Bạn có muốn tiếp tục đặt không?";
            }
            return new()
            {
                StatusCode = 200, Message = "Success",
                Data = new ScheduleConflictResponse { HasConflict = conflicts.Count > 0, Message = message, Conflicts = conflicts }
            };
        }

        /// <summary>Thời gian giữ chỗ tạm 1 ca khi người dùng ở trang thanh toán</summary>
        public static TimeSpan SlotHoldDuration => RuntimeSettings.Minutes(SettingKeys.BookingSlotHoldMinutes);
        /// <summary>Số ca tối đa trong 1 lần đặt liên tiếp / giữ chỗ tạm</summary>
        internal static int MaxSlotsPerOrder => RuntimeSettings.Int(SettingKeys.BookingMaxSlotsPerOrder);

        /// <summary>
        /// Số tiền người giữ chỗ phải trả nếu đặt đúng lựa chọn này, tính như CreateBookingAsync: gộp ca liền nhau, giảm giá gói định kỳ,
        /// voucher (1 ca), phần của người tạo đơn khi chia tiền. Chỉ dùng để chặn giữ chỗ khi số dư không đủ
        /// </summary>
        private async Task<decimal> EstimateHoldAmountAsync(Guid userId, List<CourtSlot> targets, CreateBookingRequest request)
        {
            // Bản sao: MergeConsecutiveSlots sửa trực tiếp các ca truyền vào
            var sessions = MergeConsecutiveSlots(targets
                .Select(s => new CourtSlot { Id = s.Id, CourtId = s.CourtId, StartTime = s.StartTime, EndTime = s.EndTime, Price = s.Price }).ToList());
            int discount = WeeklyPackageError(sessions) == null
                ? await _context.Courts.Where(c => c.Id == sessions[0].CourtId).Select(c => c.Facility.RecurringDiscountPercent).FirstOrDefaultAsync()
                : 0;
            decimal total = sessions.Sum(s => discount > 0 ? Math.Round(s.Price * (100 - discount) / 100m, 0) : s.Price);

            if (request.VoucherId.HasValue && targets.Count == 1)
            {
                var now = DateTimeOffset.UtcNow;
                var percent = await _context.Vouchers.AsNoTracking()
                    .Where(v => v.Id == request.VoucherId.Value && v.UserId == userId && !v.IsDeleted && v.Status == VoucherStatuses.Active && v.ExpiredDate > now)
                    .Select(v => (int?)v.DiscountPercent).FirstOrDefaultAsync();
                if (percent.HasValue) total -= Math.Min(total, Math.Round(total * percent.Value / 100m, 0));
            }

            int friends = request.ParticipantIds?.Where(id => id != Guid.Empty && id != userId).Distinct().Count() ?? 0;
            if (friends > 0 && sessions.Count == 1) total -= Math.Floor(total / (friends + 1)) * friends;
            return total;
        }

        /// <summary>
        /// Ca còn đặt / giữ được bởi người này: Available, hoặc đang được chính họ giữ chỗ tạm, hoặc giữ chỗ tạm đã quá hạn.
        /// Ca Locking của đơn chia tiền (HeldUntil = null) không tính là trống
        /// </summary>
        internal static bool IsFreeFor(CourtSlot slot, Guid userId, DateTimeOffset now) =>
            slot.Status == CourtSlotStatus.Available
            || (slot.Status == CourtSlotStatus.Locking && slot.HeldUntil != null && (slot.HeldByUserId == userId || slot.HeldUntil <= now));

        private static void ClearHold(CourtSlot slot)
        {
            slot.Status = CourtSlotStatus.Available;
            slot.HeldByUserId = null;
            slot.HeldUntil = null;
        }

        public async Task<ApiResponse<object?>> HoldSlotsAsync(Guid userId, CreateBookingRequest request)
        {
            if (request == null) return new ApiResponse<object?> { StatusCode = 400, Message = "Dữ liệu giữ chỗ không hợp lệ", Data = null };

            var (slotIds, resolveError) = await ResolveTargetSlotIdsAsync(request.CourtSlotId, request.CourtSlotIds, request.NumberOfSlots);
            if (resolveError != null) return resolveError;
            if (slotIds!.Count > MaxSlotsPerOrder)
                return new ApiResponse<object?> { StatusCode = 400, Message = $"Mỗi lần giữ chỗ tối đa {MaxSlotsPerOrder} ca (bạn đang chọn {slotIds.Count} ca).", Data = null };

            var now = DateTimeOffset.UtcNow;
            var heldUntil = now + SlotHoldDuration;
            using var transaction = await _context.Database.BeginTransactionAsync();

            var targets = new List<CourtSlot>();
            foreach (var slotId in slotIds!)
            {
                var slot = await _slotRepo.GetSlotForUpdateAsync(slotId);
                if (slot == null)
                {
                    await transaction.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 404, Message = $"Không tìm thấy ca sân ({slotId})", Data = null };
                }
                if (slot.StartTime <= now)
                {
                    await transaction.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Ca sân đã qua giờ bắt đầu, không thể giữ chỗ", Data = null };
                }
                if (!IsFreeFor(slot, userId, now))
                {
                    await transaction.RollbackAsync();
                    return new ApiResponse<object?>
                    {
                        StatusCode = 409,
                        Message = $"Ca sân ({VietnamTime.Format(slot.StartTime, "HH:mm")} - {VietnamTime.Format(slot.EndTime, "HH:mm")} ngày {VietnamTime.Format(slot.StartTime, "dd/MM/yyyy")}) đã có người đặt, đang được người khác giữ chỗ hoặc đang bảo trì",
                        Data = null
                    };
                }
                targets.Add(slot);
            }

            // Chỉ giữ được lượt mình trả nổi: tránh 1 tài khoản không có tiền giữ (và gia hạn) mãi các ca của người khác
            decimal required = await EstimateHoldAmountAsync(userId, targets, request);
            var wallet = await _walletRepo.GetOrCreateWalletAsync(userId);
            if (wallet.Balance < required)
            {
                await transaction.RollbackAsync();
                return new InsufficientBalance(required, wallet.Balance,
                    $"Số dư không đủ để giữ chỗ (cần {required:N0} Điểm, hiện có {wallet.Balance:N0} Điểm). Vui lòng nạp thêm rồi chọn lại ca.").ToResponse<object?>();
            }

            // Mỗi người chỉ giữ 1 lượt chọn: nhả các ca đang giữ trước đó không nằm trong lượt này
            var previousIds = await _context.CourtSlots.AsNoTracking()
                .Where(s => s.HeldByUserId == userId && s.Status == CourtSlotStatus.Locking && !slotIds!.Contains(s.Id))
                .Select(s => s.Id).ToListAsync();
            await ReleaseLockedAsync(previousIds, s => s.HeldByUserId == userId);

            foreach (var slot in targets)
            {
                slot.Status = CourtSlotStatus.Locking;
                slot.HeldByUserId = userId;
                slot.HeldUntil = heldUntil;
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Đã giữ chỗ trong {(int)SlotHoldDuration.TotalMinutes} phút, vui lòng thanh toán trước khi hết hạn",
                Data = new { courtSlotIds = slotIds, heldUntil = VietnamTime.ToVietnam(heldUntil), holdSeconds = (int)SlotHoldDuration.TotalSeconds }
            };
        }

        public async Task<ApiResponse<object?>> ReleaseHoldsAsync(Guid userId)
        {
            var ids = await _context.CourtSlots.AsNoTracking()
                .Where(s => s.HeldByUserId == userId && s.Status == CourtSlotStatus.Locking)
                .Select(s => s.Id).ToListAsync();
            int released = 0;
            if (ids.Count > 0)
            {
                using var transaction = await _context.Database.BeginTransactionAsync();
                released = await ReleaseLockedAsync(ids, s => s.HeldByUserId == userId);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            return new ApiResponse<object?> { StatusCode = 200, Message = "Đã nhả chỗ", Data = new { released } };
        }

        /// <summary>
        /// Khóa dòng (trong transaction của người gọi) rồi kiểm tra lại trước khi nhả: ca có thể vừa được đặt xong / gia hạn,
        /// đọc trước rồi ghi đè sẽ trả nhầm ca Booked về Available
        /// </summary>
        private async Task<int> ReleaseLockedAsync(IEnumerable<Guid> ids, Func<CourtSlot, bool> stillHeld)
        {
            int released = 0;
            foreach (var id in ids.OrderBy(i => i))
            {
                var slot = await _slotRepo.GetSlotForUpdateAsync(id);
                if (slot == null || slot.Status != CourtSlotStatus.Locking || slot.HeldUntil == null || !stillHeld(slot)) continue;
                ClearHold(slot);
                released++;
            }
            return released;
        }

        public async Task<int> ExpireSlotHoldsAsync(DateTimeOffset now)
        {
            var ids = await _context.CourtSlots
                .Where(s => s.Status == CourtSlotStatus.Locking && s.HeldUntil != null && s.HeldUntil <= now)
                .Select(s => s.Id)
                .ToListAsync();
            if (ids.Count == 0) return 0;

            using var transaction = await _context.Database.BeginTransactionAsync();
            int released = await ReleaseLockedAsync(ids, s => s.HeldUntil <= now);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return released;
        }

        public async Task<ApiResponse<object?>> CreateBookingAsync(Guid hostId, CreateBookingRequest request)
        {
            if (request == null)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Dữ liệu đặt sân không hợp lệ", Data = null };
            }

            // Bị tự động cấm đặt sân do hủy đơn liên tục
            var bookingBannedUntil = await _context.Accounts.AsNoTracking().Where(a => a.Id == hostId).Select(a => a.BookingBannedUntil).FirstOrDefaultAsync();
            if (bookingBannedUntil.HasValue && bookingBannedUntil > DateTimeOffset.UtcNow)
                return new ApiResponse<object?>
                {
                    StatusCode = 403,
                    Message = $"Bạn đã hủy đơn đặt sân quá nhiều lần nên bị tạm khóa quyền đặt sân đến {VietnamTime.Format(bookingBannedUntil.Value)}.",
                    Data = new { bookingBannedUntil }
                };

            var (sortedSlotIdsToLock, resolveError) = await ResolveTargetSlotIdsAsync(
                request.CourtSlotId,
                request.CourtSlotIds,
                request.NumberOfSlots);

            if (resolveError != null)
            {
                return resolveError;
            }

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // 1. Pessimistic Lock toàn bộ các ca sân cần đặt
                var lockedSlots = new List<CourtSlot>();
                var now = DateTimeOffset.UtcNow;

                foreach (var slotId in sortedSlotIdsToLock!)
                {
                    var slot = await _slotRepo.GetSlotForUpdateAsync(slotId);
                    if (slot == null)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 404, Message = $"Không tìm thấy ca sân ({slotId})", Data = null };
                    }

                    if (slot.StartTime <= now)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = $"Ca sân ({VietnamTime.Format(slot.StartTime, "HH:mm")} - {VietnamTime.Format(slot.EndTime, "HH:mm")} ngày {VietnamTime.Format(slot.StartTime, "dd/MM/yyyy")}) đã qua giờ bắt đầu, không thể đặt",
                            Data = null
                        };
                    }

                    if (!IsFreeFor(slot, hostId, now))
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = $"Ca sân ({VietnamTime.Format(slot.StartTime, "HH:mm")} - {VietnamTime.Format(slot.EndTime, "HH:mm")} ngày {VietnamTime.Format(slot.StartTime, "dd/MM/yyyy")}) đã có người đặt, đang được người khác giữ chỗ hoặc đang bảo trì",
                            Data = null
                        };
                    }

                    if (slot.Price < 0)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Giá ca sân trong hệ thống không hợp lệ", Data = null };
                    }

                    if (!await IsCourtBookableAsync(slot.CourtId))
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 400, Message = CourtNotBookableMessage, Data = null };
                    }

                    if (await _context.Courts.AnyAsync(c => c.Id == slot.CourtId && c.Facility.IsSuspended))
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 400, Message = FacilitySuspensionRules.BookingBlockedMessage, Data = null };
                    }

                    lockedSlots.Add(slot);
                }

                // Sắp xếp lại theo thứ tự thời gian tăng dần
                lockedSlots = lockedSlots.OrderBy(s => s.StartTime).ToList();
                // Các ca liền nhau cùng sân gộp thành 1 ca dài -> 1 đơn, 1 mã QR (VD 8 ca 15 phút 11:30 - 13:30)
                int pickedSlots = lockedSlots.Count;
                lockedSlots = MergeConsecutiveSlots(lockedSlots);

                // Voucher chỉ áp dụng cho 1 ca lẻ: không áp cho nhiều ca (kể cả ca liền nhau gộp thành 1 đơn) hay gói định kỳ
                if (request.VoucherId.HasValue && (pickedSlots != 1 || request.IsRecurring))
                {
                    await transaction.RollbackAsync();
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = VoucherService.SingleSlotOnlyMessage,
                        Data = null
                    };
                }

                // 2. BẢO MẬT GIÁ TIỀN: Tự tính tổng tiền từ giá gốc của CourtSlot trong DB (bỏ qua request.TotalAmount từ Client).
                //    Gói định kỳ (từ 4 buổi cùng sân, cùng thứ + giờ, các tuần liên tiếp): chỉ hủy được cả gói.
                //    Mỗi buổi giảm theo % chủ sân đặt cho cơ sở (RecurringDiscountPercent, chủ sân chịu); 0% thì giữ 100% giá gốc.
                //    Khách chọn đặt định kỳ (IsRecurring) mà các buổi không thành gói thì báo lỗi, không đặt thành ca lẻ
                var packageError = WeeklyPackageError(lockedSlots);
                bool isPackage = packageError == null;
                if (request.IsRecurring && !isPackage)
                {
                    await transaction.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Không đặt được gói định kỳ: {packageError}", Data = null };
                }
                var courtIdOfPackage = lockedSlots[0].CourtId;
                int discountPercent = isPackage ? await _context.Courts.Where(c => c.Id == courtIdOfPackage)
                    .Select(c => c.Facility.RecurringDiscountPercent).FirstOrDefaultAsync() : 0;
                bool isDiscounted = discountPercent > 0;
                var prices = lockedSlots.ToDictionary(s => s.Id, s => isDiscounted ? Math.Round(s.Price * (100 - discountPercent) / 100m, 0) : s.Price);
                decimal originalAmount = lockedSlots.Sum(s => s.Price);
                decimal grandTotalAmount = prices.Values.Sum();

                // Lưu riêng phần giảm giá do chủ sân áp dụng.
                decimal recurringDiscountAmount = originalAmount - grandTotalAmount;

                // Phần giảm giá do voucher tài trợ.
                decimal voucherDiscountAmount = 0m;
                Guid? appliedVoucherId = null;

                Guid? packageId = isPackage ? Guid.NewGuid() : null;
                if (isPackage && request.ParticipantIds?.Any(id => id != Guid.Empty && id != hostId) == true)
                {
                    await transaction.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Gói đặt sân định kỳ không hỗ trợ chia tiền. Vui lòng thanh toán cả gói hoặc đặt từng buổi.", Data = null };
                }

                // 3. Kiểm tra danh sách bạn bè góp tiền: có chọn người góp thì là đơn chia tiền (kể cả FE quên gửi IsSplitPayment = true),
                //    tránh trừ đủ tiền của người tạo đơn trong khi bạn bè không nhận được lời mời
                var friendIds = request.ParticipantIds != null
                    ? request.ParticipantIds.Where(id => id != Guid.Empty && id != hostId).Distinct().ToList()
                    : new List<Guid>();

                if (friendIds.Count > 0)
                {
                    var validFriendsCount = await _context.Accounts.CountAsync(a => friendIds.Contains(a.Id) && a.IsActive);
                    if (validFriendsCount != friendIds.Count)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = "Một hoặc nhiều người chơi được mời góp tiền không tồn tại hoặc tài khoản đang bị khóa",
                            Data = null
                        };
                    }
                }

                // 4. Kiểm tra và áp dụng voucher.
                bool isSplit = friendIds.Count > 0;
                // Bạn bè góp tiền theo từng đơn: chỉ chia tiền khi tạo đúng 1 đơn (các ca liền nhau trên 1 sân con),
                // tránh bạn bè chỉ góp đơn đầu còn các đơn khác tự hủy sau hạn góp
                if (isSplit && lockedSlots.Count != 1)
                {
                    await transaction.RollbackAsync();
                    return new ApiResponse<object?> { StatusCode = 400, Message = SplitSingleBookingMessage, Data = null };
                }
                if (request.VoucherId.HasValue)
                {
                    // Tạm thời chưa hỗ trợ voucher với thanh toán chia tiền.
                    if (isSplit)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = "Hiện tại voucher không hỗ trợ đơn đặt sân chia tiền.",
                            Data = null
                        };
                    }

                    var (voucher, voucherError) =
                        await _voucherService.ValidateAndUseVoucherAsync(
                            request.VoucherId.Value,
                            hostId,
                            await _context.Courts.AsNoTracking().Where(c => c.Id == lockedSlots[0].CourtId).Select(c => c.FacilityId).FirstAsync()
                        );

                    if (voucherError != null || voucher == null)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = voucherError ?? "Không thể sử dụng voucher.",
                            Data = null
                        };
                    }

                    // Voucher được tính trên giá sau khi đã áp dụng recurring discount.
                    voucherDiscountAmount = Math.Round(
                        grandTotalAmount * voucher.DiscountPercent / 100m,
                        0
                    );

                    // Không cho phép tổng tiền âm.
                    voucherDiscountAmount = Math.Min(voucherDiscountAmount, grandTotalAmount);

                    grandTotalAmount -= voucherDiscountAmount;

                    // Chỉ có đúng một Booking khi sử dụng voucher.
                    prices[lockedSlots[0].Id] = grandTotalAmount;

                    appliedVoucherId = voucher.Id;
                }

                // 5. Chia tiền: tổng tiền mỗi ca chia đều cho số người (làm tròn xuống), phần lẻ người tạo đơn trả.
                //    Người tạo đơn trả phần mình ngay; đơn chia tiền chờ mọi người trả đủ trong hạn mới được xác nhận
                int totalPeople = 1 + friendIds.Count;
                var shares = lockedSlots.ToDictionary(s => s.Id, s =>
                {
                    decimal perFriend = isSplit ? Math.Floor(prices[s.Id] / totalPeople) : 0m;
                    return (PerFriend: perFriend, Host: prices[s.Id] - perFriend * friendIds.Count);
                });
                decimal hostTotal = shares.Values.Sum(x => x.Host);

                var wallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(hostId);
                if (wallet.Balance < hostTotal)
                {
                    await transaction.RollbackAsync();
                    return new InsufficientBalance(hostTotal, wallet.Balance).ToResponse<object?>(isSplit
                        ? $"Số dư không đủ để trả phần của bạn ({hostTotal:N0} Điểm, số dư hiện tại {wallet.Balance:N0} Điểm)"
                        : $"Số dư không đủ để thanh toán {lockedSlots.Count} ca sân (Cần {grandTotalAmount:N0} Điểm, số dư hiện tại {wallet.Balance:N0} Điểm)");
                }

                var createdBookings = new List<Booking>();

                // 6. Tạo Booking cho từng ca; tiền của người trả được tạm giữ trong FrozenBalance của chính họ
                foreach (var slot in lockedSlots)
                {
                    var share = shares[slot.Id];
                    // Đơn chia tiền giữ chỗ ca (Locking) tới khi đủ tiền; hạn góp 30 phút và không quá giờ bắt đầu
                    slot.Status = isSplit ? CourtSlotStatus.Locking : CourtSlotStatus.Booked;
                    slot.HeldByUserId = null;
                    slot.HeldUntil = null;

                    var booking = new Booking
                    {
                        Id = Guid.NewGuid(),
                        HostId = hostId,
                        CourtSlotId = slot.Id,
                        TotalAmount = prices[slot.Id],
                        OriginalAmount = slot.Price,
                        DiscountType = isDiscounted ? BulkBookingDiscountType : null,
                        RecurringGroupId = packageId,
                        VoucherId = appliedVoucherId,
                        DiscountAmount = voucherDiscountAmount,
                        Status = isSplit ? BookingStatus.PENDING : BookingStatus.PAID,
                        PaymentDeadline = isSplit ? (now.Add(SplitPaymentWindow) < slot.StartTime ? now.Add(SplitPaymentWindow) : slot.StartTime) : null,
                        CreatedAt = now
                    };
                    _context.Bookings.Add(booking);
                    createdBookings.Add(booking);

                    var hostPart = new BookingParticipant
                    {
                        Id = Guid.NewGuid(),
                        BookingId = booking.Id,
                        UserId = hostId,
                        AmountContributed = share.Host,
                        QrCode = QrTokens.New(QrTokens.BookingPrefix)
                    };
                    _context.BookingParticipants.Add(hostPart);
                    var holdError = await BookingPayoutHelper.HoldAsync(_context, _walletRepo, hostPart);
                    if (holdError != null)
                    {
                        await transaction.RollbackAsync();
                        return holdError.ToResponse<object?>();
                    }

                    foreach (var friendId in friendIds)
                    {
                        _context.BookingParticipants.Add(new BookingParticipant
                        {
                            Id = Guid.NewGuid(),
                            BookingId = booking.Id,
                            UserId = friendId,
                            AmountContributed = share.PerFriend,
                            PaymentStatus = PaymentStatus.PENDING,
                            QrCode = QrTokens.New(QrTokens.BookingPrefix)
                        });
                    }
                }

                var bookedPlace = await _context.Courts.AsNoTracking().Where(c => c.Id == lockedSlots[0].CourtId).Select(c => new { c.CategoryId, c.FacilityId }).FirstAsync();
                ActivityLog.Add(_context, hostId, ActivityLog.BookCourt, bookedPlace.CategoryId, bookedPlace.FacilityId, createdBookings[0].Id, lockedSlots[0].StartTime);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                var firstBooking = createdBookings.First();
                var bookedInfo = await GetBookingNotifyInfoAsync(firstBooking.Id);
                string slotText = isPackage ? $"gói {lockedSlots.Count} buổi định kỳ hằng tuần" + (isDiscounted ? $" (giảm {discountPercent}%)" : "")
                    : lockedSlots.Count == 1 ? "1 ca" : $"{lockedSlots.Count} ca liên tiếp";
                if (bookedInfo != null)
                {
                    if (isSplit)
                    {
                        string deadline = VietnamTime.Format(firstBooking.PaymentDeadline!.Value);
                        await NotifyBookingAsync(hostId, "Đã giữ chỗ, chờ góp tiền",
                            $"Bạn đã giữ {slotText} tại {bookedInfo.FacilityName} - {bookedInfo.CourtName}, bắt đầu {PlayTime(bookedInfo.StartTime)}. Đã trả phần của bạn {hostTotal:N0} Điểm. Đơn được xác nhận khi mọi người góp đủ trước {deadline}.", firstBooking.Id);
                        foreach (var friendId in friendIds)
                            await NotifyBookingAsync(friendId, "Bạn được mời góp tiền đặt sân",
                                $"{bookedInfo.HostName} mời bạn góp {shares.Values.Sum(x => x.PerFriend):N0} Điểm cho {slotText} tại {bookedInfo.FacilityName} - {bookedInfo.CourtName} ({PlayTime(bookedInfo.StartTime)}). Hãy trả trước {deadline}, quá hạn đơn sẽ tự hủy.", firstBooking.Id);
                    }
                    else
                    {
                        await NotifyBookingAsync(hostId, "Đặt sân thành công",
                            $"Bạn đã đặt {slotText} tại {bookedInfo.FacilityName} - {bookedInfo.CourtName}, bắt đầu {PlayTime(bookedInfo.StartTime)}. Đã thanh toán {grandTotalAmount:N0} Điểm.", firstBooking.Id);
                        if (bookedInfo.OwnerId != hostId)
                            await NotifyBookingAsync(bookedInfo.OwnerId, "Có đơn đặt sân mới",
                                $"{bookedInfo.HostName} vừa đặt {slotText} tại {bookedInfo.FacilityName} - {bookedInfo.CourtName}, bắt đầu {PlayTime(bookedInfo.StartTime)}.", firstBooking.Id);
                        await SendTicketEmailsAsync(createdBookings.Select(b => b.Id));
                    }
                }
                return new ApiResponse<object?>
                {
                    StatusCode = 201,
                    Message = isSplit
                        ? $"Đã giữ chỗ {slotText}. Bạn đã trả {hostTotal:N0} Điểm; đơn được xác nhận khi {friendIds.Count} người còn lại góp đủ trước {VietnamTime.Format(firstBooking.PaymentDeadline!.Value)}."
                        : isPackage
                            ? $"Đặt thành công gói {lockedSlots.Count} buổi định kỳ hằng tuần! "
                                + (isDiscounted
                                    ? $"Giảm {discountPercent}% ({recurringDiscountAmount:N0} Điểm), "
                                    : "")
                                + (voucherDiscountAmount > 0
                                    ? $"Voucher giảm thêm {voucherDiscountAmount:N0} Điểm. "
                                    : "")
                                + $"Tổng thanh toán: {grandTotalAmount:N0} Điểm. "
                                + $"Gói chỉ hủy được toàn bộ, trước buổi đầu tiên {PackageCancelWindow.TotalHours:0}h."
                        : lockedSlots.Count == 1
                            ? $"Đặt sân thành công! Đã thanh toán {grandTotalAmount:N0} Điểm."+ (voucherDiscountAmount > 0
                            ? $" Đã áp dụng voucher, tiết kiệm {voucherDiscountAmount:N0} Điểm."
                            : "")
                            : $"Đặt thành công {lockedSlots.Count} ca sân! Tổng thanh toán: {grandTotalAmount:N0} Điểm.",
                    Data = new
                    {
                        id = firstBooking.Id,
                        bookingIds = createdBookings.Select(b => b.Id).ToList(),
                        totalSlots = lockedSlots.Count,
                        pickedSlots,
                        isRecurringPackage = isPackage,
                        recurringGroupId = packageId,
                        originalAmount,
                        discountPercent,
                        discountType = isDiscounted ? BulkBookingDiscountType : null,
                        discountAmount = originalAmount - grandTotalAmount,
                        recurringDiscountAmount,
                        voucherId = appliedVoucherId,
                        voucherDiscountAmount,
                        totalAmount = grandTotalAmount,
                        totalAmountPaid = hostTotal,
                        isSplitPayment = isSplit,
                        paymentDeadline = firstBooking.PaymentDeadline.HasValue ? VietnamTime.ToVietnam(firstBooking.PaymentDeadline.Value) : (DateTimeOffset?)null,
                        remainingBalance = wallet.Balance,
                        bookings = createdBookings.Select((b, idx) => new
                        {
                            bookingId = b.Id,
                            courtSlotId = lockedSlots[idx].Id,
                            courtId = lockedSlots[idx].CourtId,
                            startTime = lockedSlots[idx].StartTime,
                            endTime = lockedSlots[idx].EndTime,
                            slotPrice = lockedSlots[idx].Price,
                            amount = prices[lockedSlots[idx].Id],
                            status = b.Status.ToString()
                        }).ToList()
                    }
                };
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "CreateBookingAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau.", Data = null };
            }
        }

        /// <summary>Hạn để mọi người trả đủ phần của mình khi chia tiền</summary>
        private static TimeSpan SplitPaymentWindow => RuntimeSettings.Minutes(SettingKeys.BookingSplitPaymentMinutes);
        /// <summary>Nhắc người đặt trả bù khi đơn chia tiền còn chừng này thời gian trước khi tự hủy</summary>
        internal static TimeSpan SplitReminderBefore => RuntimeSettings.Minutes(SettingKeys.BookingSplitReminderMinutes);

        /// <summary>Đơn chia tiền đã đủ người trả: xác nhận đơn và ca sân</summary>
        private static bool ConfirmIfFullyPaid(Booking booking)
        {
            if (booking.Status != BookingStatus.PENDING) return false;
            if (booking.Participants.Any(p => !p.IsDeleted && p.PaymentStatus == PaymentStatus.PENDING)) return false;
            booking.Status = BookingStatus.PAID;
            booking.PaymentDeadline = null;
            if (booking.CourtSlot != null) booking.CourtSlot.Status = CourtSlotStatus.Booked;
            return true;
        }

        private async Task NotifyConfirmedAsync(Booking booking)
        {
            var info = await GetBookingNotifyInfoAsync(booking.Id);
            if (info == null) return;
            foreach (var userId in booking.Participants.Where(p => !p.IsDeleted).Select(p => p.UserId).Distinct())
                await NotifyBookingAsync(userId, "Đơn đặt sân đã đủ tiền",
                    $"Mọi người đã góp đủ, đơn tại {info.FacilityName} - {info.CourtName} ({PlayTime(info.StartTime)}) đã được xác nhận. Vé QR đã sẵn sàng.", booking.Id);
            if (info.OwnerId != booking.HostId)
                await NotifyBookingAsync(info.OwnerId, "Có đơn đặt sân mới",
                    $"{info.HostName} vừa đặt sân tại {info.FacilityName} - {info.CourtName}, bắt đầu {PlayTime(info.StartTime)}.", booking.Id);
            await SendTicketEmailsAsync(new[] { booking.Id });
        }

        public async Task<ApiResponse<object?>> JoinBookingAsync(Guid userId, Guid bookingId)
        {
            // Người được mời trả phần của mình: tiền tạm giữ trong ví của chính họ tới khi chơi xong
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE");
                var booking = await _context.Bookings.Include(b => b.CourtSlot).Include(b => b.Participants)
                    .FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted);
                if (booking == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

                if (booking.Status == BookingStatus.CANCELLED)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân này đã bị hủy, không thể góp tiền", Data = null };
                if (booking.Status != BookingStatus.PENDING)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân đã được xác nhận, không cần góp thêm", Data = null };
                if (booking.PaymentDeadline.HasValue && booking.PaymentDeadline <= DateTimeOffset.UtcNow)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đã quá hạn góp tiền, đơn sẽ tự hủy", Data = null };

                var participant = booking.Participants.FirstOrDefault(p => p.UserId == userId && !p.IsDeleted);
                if (participant == null || participant.PaymentStatus != PaymentStatus.PENDING)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Không tìm thấy yêu cầu góp tiền hoặc bạn đã trả rồi", Data = null };

                var holdError = await BookingPayoutHelper.HoldAsync(_context, _walletRepo, participant);
                if (holdError != null)
                {
                    await transaction.RollbackAsync();
                    return holdError.ToResponse<object?>();
                }
                participant.QrCode ??= QrTokens.New(QrTokens.BookingPrefix);
                bool confirmed = ConfirmIfFullyPaid(booking);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                if (confirmed) await NotifyConfirmedAsync(booking);

                int remaining = booking.Participants.Count(p => !p.IsDeleted && p.PaymentStatus == PaymentStatus.PENDING);
                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = confirmed ? "Góp tiền thành công. Mọi người đã góp đủ, đơn đặt sân đã được xác nhận" : $"Góp tiền thành công. Còn {remaining} người chưa góp",
                    Data = new { bookingId = booking.Id, status = booking.Status.ToString(), amountPaid = participant.AmountContributed, remainingParticipants = remaining }
                };
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Join booking {BookingId} failed for user {UserId}", bookingId, userId);
                return new ApiResponse<object?> { StatusCode = 500, Message = "Góp tiền thất bại, vui lòng thử lại sau", Data = null };
            }
        }

        /// <summary>Người tạo đơn trả nốt phần của những người chưa góp để xác nhận đơn ngay</summary>
        public async Task<ApiResponse<object?>> PayRemainingAsync(Guid hostId, Guid bookingId)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE");
                var booking = await _context.Bookings.Include(b => b.CourtSlot).Include(b => b.Participants)
                    .FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted);
                if (booking == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };
                if (booking.HostId != hostId)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ người tạo đơn mới được trả thay", Data = null };
                if (booking.Status != BookingStatus.PENDING)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn không ở trạng thái chờ góp tiền", Data = null };
                if (booking.PaymentDeadline.HasValue && booking.PaymentDeadline <= DateTimeOffset.UtcNow)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đã quá hạn góp tiền, đơn sẽ tự hủy", Data = null };

                var unpaid = booking.Participants.Where(p => !p.IsDeleted && p.PaymentStatus == PaymentStatus.PENDING).ToList();
                decimal amount = unpaid.Sum(p => p.AmountContributed);
                var hostPart = booking.Participants.First(p => p.UserId == hostId && !p.IsDeleted);

                // Phần trả thêm của người tạo đơn được giữ như 1 khoản riêng; người chưa góp bị bỏ khỏi đơn
                var extra = new BookingParticipant { BookingId = booking.Id, UserId = hostId, AmountContributed = amount };
                var holdError = await BookingPayoutHelper.HoldAsync(_context, _walletRepo, extra);
                if (holdError != null)
                {
                    await transaction.RollbackAsync();
                    return holdError.ToResponse<object?>();
                }
                hostPart.AmountContributed += amount;
                foreach (var p in unpaid) p.IsDeleted = true;
                ConfirmIfFullyPaid(booking);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                await NotifyConfirmedAsync(booking);
                foreach (var p in unpaid)
                    await NotifyBookingAsync(p.UserId, "Bạn không cần góp tiền nữa", "Người tạo đơn đã trả thay phần của bạn, bạn đã được bỏ khỏi đơn đặt sân này.", booking.Id);

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đã trả thêm {amount:N0} Điểm, đơn đặt sân đã được xác nhận",
                    Data = new { bookingId = booking.Id, status = booking.Status.ToString(), extraPaid = amount }
                };
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Pay remaining for booking {BookingId} failed", bookingId);
                return new ApiResponse<object?> { StatusCode = 500, Message = "Thanh toán thất bại, vui lòng thử lại sau", Data = null };
            }
        }

        /// <summary>
        /// Đơn chia tiền sắp tự hủy (còn không quá SplitReminderBefore, mặc định 15 phút) mà vẫn có người chưa góp: nhắc người đặt trả bù (thông báo trong app,
        /// SignalR + push). Mỗi đơn chỉ nhắc 1 lần. Trả về số đơn đã nhắc
        /// </summary>
        public async Task<int> RemindUnpaidSplitBookingsAsync(DateTimeOffset now)
        {
            var due = await _context.Bookings.AsNoTracking()
                .Where(b => !b.IsDeleted && b.Status == BookingStatus.PENDING && b.SplitReminderSentAt == null
                    && b.PaymentDeadline != null && b.PaymentDeadline > now && b.PaymentDeadline <= now + SplitReminderBefore)
                .Select(b => new
                {
                    b.Id, b.HostId, Deadline = b.PaymentDeadline!.Value,
                    Unpaid = b.Participants.Where(p => !p.IsDeleted && p.PaymentStatus == PaymentStatus.PENDING).Select(p => p.AmountContributed).ToList()
                })
                .Take(200).ToListAsync();

            int reminded = 0;
            foreach (var b in due)
            {
                if (b.Unpaid.Count == 0) continue;
                // Đánh dấu trước khi gửi: worker chạy song song không nhắc 2 lần
                int claimed = await _context.Bookings.Where(x => x.Id == b.Id && x.SplitReminderSentAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.SplitReminderSentAt, now));
                if (claimed == 0) continue;

                int minutesLeft = Math.Max(1, (int)Math.Ceiling((b.Deadline - now).TotalMinutes));
                await NotifyBookingAsync(b.HostId, "Đơn chia tiền sắp bị hủy",
                    $"Còn {b.Unpaid.Count} người chưa góp tiền. Bạn hãy bấm vào đây để trả bù khoản thiếu ({b.Unpaid.Sum():N0} Điểm), nếu không sân sẽ bị hủy sau {minutesLeft}p.", b.Id);
                reminded++;
            }
            return reminded;
        }

        /// <summary>Đơn chia tiền quá hạn mà chưa đủ người trả: hủy đơn, hoàn tiền người đã trả, mở lại ca</summary>
        public async Task<int> ExpireUnpaidSplitBookingsAsync(DateTimeOffset now)
        {
            var ids = await _context.Bookings.AsNoTracking()
                .Where(b => !b.IsDeleted && b.Status == BookingStatus.PENDING && b.PaymentDeadline != null && b.PaymentDeadline <= now)
                .Select(b => b.Id).Take(200).ToListAsync();

            int expired = 0;
            foreach (var bookingId in ids)
            {
                try
                {
                    Booking? booking;
                    using (var tx = await _context.Database.BeginTransactionAsync())
                    {
                        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE");
                        booking = await _context.Bookings.Include(b => b.CourtSlot).Include(b => b.Participants)
                            .FirstOrDefaultAsync(b => b.Id == bookingId && b.Status == BookingStatus.PENDING);
                        if (booking == null) { await tx.RollbackAsync(); continue; }

                        const string reason = "Hết hạn góp tiền nhưng chưa đủ người trả";
                        decimal held = booking.Participants.Where(p => !p.IsDeleted && p.PaymentStatus == PaymentStatus.HELD).Sum(p => p.AmountContributed);
                        _context.BookingCancellations.Add(new BookingCancellation
                        {
                            Id = Guid.NewGuid(), BookingId = booking.Id, CancelledBy = booking.HostId, Reason = reason, RefundAmount = held, PenaltyAmount = 0
                        });
                        await BookingPayoutHelper.RefundAsync(_context, _walletRepo, _configuration, booking, held, "SPLIT_EXPIRED");
                        booking.Status = BookingStatus.CANCELLED;
                        booking.PaymentDeadline = null;
                        if (booking.CourtSlot.Status == CourtSlotStatus.Locking) await BookingSlotRelease.ReleaseAsync(_context, booking, CourtSlotStatus.Available);
                        await _context.SaveChangesAsync();
                        await tx.CommitAsync();
                    }
                    expired++;
                    foreach (var p in booking.Participants.Where(p => !p.IsDeleted))
                        await NotifyBookingAsync(p.UserId, "Đơn chia tiền đã bị hủy",
                            "Đã quá hạn góp tiền nhưng chưa đủ người trả nên đơn đặt sân đã tự hủy." + (p.PaymentStatus == PaymentStatus.REFUNDED ? $" Bạn được hoàn {p.AmountContributed:N0} Điểm." : ""), booking.Id);
                    _context.ChangeTracker.Clear();
                }
                catch (Exception ex)
                {
                    _context.ChangeTracker.Clear();
                    _logger.LogError(ex, "Expire split booking {BookingId} failed", bookingId);
                }
            }
            return expired;
        }

        public async Task<ApiResponse<object?>> AddParticipantsAsync(Guid hostId, Guid bookingId, AddBookingParticipantsRequest request)
        {
            if (request?.ParticipantIds == null || request.ParticipantIds.Count == 0)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng chọn ít nhất 1 người bạn để mời vào đơn đặt sân", Data = null };
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE");
                var booking = await _context.Bookings
                    .Include(b => b.CourtSlot)
                    .Include(b => b.Participants)
                    .FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted);

                if (booking == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };
                if (booking.HostId != hostId)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ người tạo đơn (Host) mới có quyền mời thêm bạn bè", Data = null };
                if (booking.Status != BookingStatus.PENDING)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Chỉ mời thêm người góp tiền khi đơn chia tiền đang chờ góp", Data = null };
                if (booking.PaymentDeadline.HasValue && booking.PaymentDeadline <= DateTimeOffset.UtcNow)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đã quá hạn góp tiền", Data = null };

                // Không cho chia lại nếu đã có bạn bè trả phần của mình
                var active = booking.Participants.Where(p => !p.IsDeleted).ToList();
                if (active.Any(p => p.UserId != hostId && p.PaymentStatus != PaymentStatus.PENDING))
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Không thể chia lại tiền vì đã có thành viên góp tiền", Data = null };

                var existingUserIds = active.Select(p => p.UserId).ToHashSet();
                var newFriendIds = request.ParticipantIds.Where(id => id != Guid.Empty && !existingUserIds.Contains(id)).Distinct().ToList();
                if (newFriendIds.Count == 0)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Tất cả người chơi được chọn đều đã có trong danh sách tham gia", Data = null };
                if (await _context.Accounts.CountAsync(a => newFriendIds.Contains(a.Id) && a.IsActive) != newFriendIds.Count)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Một hoặc nhiều tài khoản được mời không tồn tại hoặc đã bị khóa", Data = null };

                foreach (var friendId in newFriendIds)
                {
                    var p = new BookingParticipant
                    {
                        Id = Guid.NewGuid(), BookingId = booking.Id, UserId = friendId, PaymentStatus = PaymentStatus.PENDING,
                        QrCode = QrTokens.New(QrTokens.BookingPrefix)
                    };
                    booking.Participants.Add(p);
                    _context.BookingParticipants.Add(p);
                    active.Add(p);
                }

                // Chia lại: người tạo đơn đã trả phần cũ, nay phần mới nhỏ hơn thì được hoàn chênh lệch
                int totalPeople = active.Count;
                decimal perFriend = Math.Floor(booking.TotalAmount / totalPeople);
                decimal hostShare = booking.TotalAmount - perFriend * (totalPeople - 1);
                var hostPart = active.First(p => p.UserId == hostId);
                decimal hostRefund = hostPart.AmountContributed - hostShare;
                if (hostRefund > 0)
                {
                    var hostWallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(hostId);
                    hostWallet.FrozenBalance = Math.Max(0, hostWallet.FrozenBalance - hostRefund);
                    hostWallet.Balance += hostRefund;
                    _context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.REFUND, Amount = hostRefund,
                        Status = "SPLIT_RESHARE", ReferenceId = booking.Id
                    });
                }
                hostPart.AmountContributed = hostShare;
                foreach (var p in active.Where(p => p.UserId != hostId)) p.AmountContributed = perFriend;

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var info = await GetBookingNotifyInfoAsync(booking.Id);
                foreach (var friendId in newFriendIds)
                    await NotifyBookingAsync(friendId, "Bạn được mời góp tiền đặt sân",
                        $"{info?.HostName} mời bạn góp {perFriend:N0} Điểm cho đơn tại {info?.FacilityName} - {info?.CourtName} ({(info != null ? PlayTime(info.StartTime) : "")}). Hãy trả trước {VietnamTime.Format(booking.PaymentDeadline!.Value)}.", booking.Id);

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đã thêm {newFriendIds.Count} người bạn vào đơn và cập nhật mức chia tiền ({perFriend:N0} Điểm/người)",
                    Data = new { bookingId = booking.Id, totalParticipants = totalPeople, amountPerPerson = perFriend, hostShare, hostRefunded = Math.Max(0, hostRefund) }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Add participants to booking {BookingId} failed", bookingId);
                return new ApiResponse<object?> { StatusCode = 500, Message = "Thêm người góp tiền thất bại, vui lòng thử lại sau", Data = null };
            }
        }

        internal static readonly Dictionary<int, string> PresetCancellationReasons = new()
        {
            { 1, "Thay đổi lịch trình / Bận việc đột xuất" },
            { 2, "Không đủ người chơi / Đồng đội hủy kèo" },
            { 3, "Thời tiết xấu / Không thuận lợi di chuyển" },
            { 4, "Đặt nhầm ngày, khung giờ hoặc nhầm sân" },
            { 5, "Vấn đề sức khỏe / Chấn thương" }
        };

        /// <summary>Lý do chủ sân hủy đơn (CancelReasonId). Lý do không chính đáng bị trừ Fair Play nặng hơn</summary>
        internal static readonly Dictionary<int, (string Label, bool Justified)> OwnerCancellationReasons = new()
        {
            { 1, ("Sự cố kỹ thuật sân bãi (Mất điện, hỏng đèn, ngập sân)", true) },
            { 2, ("Thời tiết xấu / Mưa bão không thể thi đấu", true) },
            { 3, ("Bảo trì sân khẩn cấp", true) },
            { 4, ("Khách vãng lai gọi báo hủy lịch", true) },
            { 5, ("Trùng lịch giải đấu / Sự kiện của cơ sở", false) },
            { 6, ("Đóng cửa sớm", false) },
            { 7, ("Sân có người khác đá", false) },
            { OwnerCustomCancelReasonId, ("Khác (Tự nhập lý do)", false) }
        };
        internal const int OwnerCustomCancelReasonId = 8;

        public ApiResponse<object> GetOwnerCancellationReasons() => new()
        {
            StatusCode = 200,
            Message = "Success",
            Data = OwnerCancellationReasons
                .Select(kvp => new { id = kvp.Key, label = kvp.Value.Label, isJustified = kvp.Value.Justified, isCustom = kvp.Key == OwnerCustomCancelReasonId })
                .ToList()
        };

        public ApiResponse<object> GetCancellationReasons()
        {
            var reasons = PresetCancellationReasons
                .Select(kvp => new { code = kvp.Key, label = kvp.Value, isCustom = false })
                .Append(new { code = 6, label = "Khác (Tự nhập lý do)", isCustom = true })
                .ToList();

            return new ApiResponse<object>
            {
                StatusCode = 200,
                Message = "Success",
                Data = reasons
            };
        }

        private static string ResolveCancellationReason(CancelBookingRequest? request)
        {
            if (request != null && request.ReasonCode.HasValue && PresetCancellationReasons.TryGetValue(request.ReasonCode.Value, out var presetReason))
            {
                return presetReason;
            }

            if (!string.IsNullOrWhiteSpace(request?.Reason))
            {
                return request.Reason.Trim();
            }

            return "Người dùng hủy đơn";
        }

        private static (string Reason, bool Justified, string? Error) ResolveOwnerCancellationReason(OwnerCancelBookingRequest? request)
        {
            if (request?.CancelReasonId is not int id || !OwnerCancellationReasons.TryGetValue(id, out var preset))
                return ("", false, $"Vui lòng chọn lý do hủy hợp lệ (CancelReasonId từ 1 đến {OwnerCancellationReasons.Count}).");

            string? note = request.Reason?.Trim();
            if (id == OwnerCustomCancelReasonId)
                return string.IsNullOrEmpty(note)
                    ? ("", false, "Vui lòng nhập lý do hủy (Reason) khi chọn lý do Khác.")
                    : ($"[Chủ sân hủy] {note}", false, null);

            return ($"[Chủ sân hủy] {preset.Label}{(string.IsNullOrEmpty(note) ? "" : $" - {note}")}", preset.Justified, null);
        }

        public async Task<ApiResponse<object?>> CancelBookingAsync(Guid bookingId, Guid userId, CancelBookingRequest? request)
        {
            // Dùng chung transaction nếu được gọi bên trong một luồng lớn hơn (vd: hủy kèo LFG)
            var ownsTransaction = _context.Database.CurrentTransaction == null;
            using var tx = ownsTransaction ? await _context.Database.BeginTransactionAsync() : null;
            try
            {
                // Khóa đơn (gói định kỳ: khóa cả gói) trước khi đọc: 2 lần hủy đồng thời / hủy trùng lúc chốt tiền không hoàn tiền 2 lần
                await LockBookingsAsync(bookingId);

                var booking = await _context.Bookings
                    .Include(b => b.CourtSlot)
                    .Include(b => b.Participants)
                    .FirstOrDefaultAsync(b => b.Id == bookingId);

                if (booking == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

                if (booking.HostId != userId)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ người tạo đơn (Host) mới có quyền hủy đặt sân", Data = null };

                // Đơn đặt tại quầy (chủ sân đã thu tiền trực tiếp): khách không tự hủy trên app
                if (ParseWalkInMetadata(booking.DynamicQRCode).IsWalkIn)
                    return new ApiResponse<object?> { StatusCode = 400, Message = WalkInSelfCancelMessage, Data = null };

                if (booking.Status == BookingStatus.CANCELLED)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân này đã được hủy trước đó", Data = null };

                if (booking.Status == BookingStatus.CHECKED_IN)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân đã check-in, không thể hủy", Data = null };

                // Ca đã bắt đầu / đã chơi xong thì người đặt không tự hủy được nữa (khiếu nại qua chức năng báo cáo)
                if (booking.CourtSlot!.StartTime <= DateTimeOffset.UtcNow)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Ca sân đã bắt đầu hoặc đã kết thúc, không thể hủy đơn đặt sân", Data = null };

                // Booking đang gắn với kèo LFG còn hoạt động: phải hủy qua kèo để hoàn tiền cho người tham gia
                var activeLfgId = await _context.LfgCards
                    .Where(c => c.BookingId == bookingId && !c.IsDeleted && c.Status != LfgCardStatus.CANCELLED)
                    .Select(c => (Guid?)c.Id)
                    .FirstOrDefaultAsync();
                if (activeLfgId.HasValue)
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Đơn đặt sân đang dùng cho kèo LFG. Vui lòng hủy kèo (POST /api/v1/lfgs/{activeLfgId}/cancel) để hoàn tiền cho người tham gia.", Data = null };

                // Đơn thuộc gói định kỳ: không hủy lẻ, chỉ hủy cả gói trước buổi đầu tiên 48h
                if (booking.RecurringGroupId.HasValue)
                    return await CancelPackageAsync(booking, userId, ResolveCancellationReason(request), tx);

                string finalReason = ResolveCancellationReason(request);
                bool wasPendingSplit = booking.Status == BookingStatus.PENDING;
                bool hadVoucher = booking.VoucherId != null;

                // Chính sách hoàn tiền bậc thang (BookingCancelPolicy); đơn chia tiền chưa đủ người trả luôn được hoàn 100%
                var now = DateTimeOffset.UtcNow;
                var (_, refundPercent, policyTier) = BookingCancelPolicy.Evaluate(booking.CourtSlot!.StartTime - now, false, wasPendingSplit);
                bool isEligibleForRefund = refundPercent > 0;

                decimal refundAmount = Math.Round(booking.TotalAmount * refundPercent / 100m, 0);
                string refundTransactionStatus = isEligibleForRefund ? "REFUNDED" : "NO_REFUND_LATE_CANCEL";

                var cancelLog = new BookingCancellation
                {
                    Id = Guid.NewGuid(),
                    BookingId = bookingId,
                    CancelledBy = userId,
                    Reason = finalReason,
                    PolicyTier = policyTier
                };
                _context.Set<BookingCancellation>().Add(cancelLog);

                // Hoàn phần được hoàn từ tiền đang giữ của từng người đã trả; phần giữ lại chuyển cho chủ sân (trừ phí nền tảng ghi vào PlatformFee)
                refundAmount = await BookingPayoutHelper.RefundAsync(_context, _walletRepo, _configuration, booking, refundAmount, refundTransactionStatus, refundPercent: refundPercent);
                decimal penaltyAmount = Math.Max(0, booking.PaidAmount - booking.RefundedAmount);
                cancelLog.RefundAmount = refundAmount;
                cancelLog.PenaltyAmount = penaltyAmount;
                var ban = await ApplyCancelBanAsync(userId, policyTier, now);
                bool voucherReturned = hadVoucher && booking.VoucherId == null;

                booking.Status = BookingStatus.CANCELLED;
                booking.PaymentDeadline = null;
                await BookingSlotRelease.ReleaseAsync(_context, booking, CourtSlotStatus.Available);

                await _context.SaveChangesAsync();
                if (tx != null) await tx.CommitAsync();

                var cancelInfo = await GetBookingNotifyInfoAsync(booking.Id);
                if (cancelInfo != null)
                {
                    // Chủ sân chỉ biết đơn khi đã xác nhận: đơn chia tiền chưa đủ tiền thì không báo chủ sân
                    if (!wasPendingSplit && cancelInfo.OwnerId != userId)
                        await NotifyBookingAsync(cancelInfo.OwnerId, "Khách đã hủy đơn đặt sân",
                            $"{cancelInfo.HostName} đã hủy đơn tại {cancelInfo.FacilityName} - {cancelInfo.CourtName} ({PlayTime(cancelInfo.StartTime)}). Lý do: {finalReason}. Ca sân đã được mở lại.", booking.Id);
                    // Báo bạn bè trong đơn chia tiền (người đã góp được hoàn theo cùng tỷ lệ, người chưa góp không cần trả nữa)
                    foreach (var p in booking.Participants.Where(p => !p.IsDeleted && p.UserId != userId).GroupBy(p => p.UserId).Select(g => g.First()))
                        await NotifyBookingAsync(p.UserId, "Đơn đặt sân đã bị người tạo hủy",
                            $"{cancelInfo.HostName} đã hủy đơn tại {cancelInfo.FacilityName} - {cancelInfo.CourtName} ({PlayTime(cancelInfo.StartTime)}). "
                            + (p.PaymentStatus is PaymentStatus.REFUNDED or PaymentStatus.RELEASED
                                ? $"Phần bạn đã góp được hoàn {refundPercent:0}% vào ví."
                                : "Bạn không cần góp tiền cho đơn này nữa."), booking.Id);
                }
                await NotifyCancelBanAsync(userId, ban, booking.Id);

                string policyMessage = (isEligibleForRefund
                        ? $"Hủy đơn thành công. Hoàn tiền {refundPercent:0}%: {refundAmount:N0} Điểm." + (penaltyAmount > 0 ? $" Phí hủy: {penaltyAmount:N0} Điểm." : "")
                        : $"Hủy đơn thành công (dưới {BookingCancelPolicy.LateRefundBefore.TotalHours:0}h trước giờ chơi nên không được hoàn tiền). Phí phạt: {penaltyAmount:N0} Điểm.")
                      + (voucherReturned ? " Voucher đã được trả lại vào ví voucher của bạn." : "")
                      + BanMessage(ban);

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = policyMessage,
                    Data = new
                    {
                        bookingId = booking.Id,
                        status = booking.Status.ToString(),
                        reason = finalReason,
                        refundStatus = refundTransactionStatus,
                        refundPercent,
                        policyTier,
                        refundAmount,
                        penaltyAmount,
                        voucherReturned,
                        bookingBannedUntil = ban?.BannedUntil
                    }
                };
            }
            catch (Exception ex)
            {
                if (tx != null) await tx.RollbackAsync();
                _logger.LogError(ex, "CancelBookingAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau.", Data = null };
            }
        }

        /// <summary>
        /// Người đặt hủy gói định kỳ: không hủy lẻ, chỉ hủy được cả gói. Mức hoàn theo bậc thang tính từ buổi ĐẦU TIÊN của gói
        /// (BookingCancelPolicy); còn dưới 48h (hoặc gói đã bắt đầu) thì không hủy được nữa.
        /// Chạy trong transaction của CancelBookingAsync
        /// </summary>
        private async Task<ApiResponse<object?>> CancelPackageAsync(Booking booking, Guid userId, string reason, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? tx)
        {
            var now = DateTimeOffset.UtcNow;
            var sessions = await _context.Bookings.Include(b => b.CourtSlot).Include(b => b.Participants)
                .Where(b => b.RecurringGroupId == booking.RecurringGroupId && !b.IsDeleted && b.Status != BookingStatus.CANCELLED)
                .OrderBy(b => b.CourtSlot.StartTime).ToListAsync();
            var first = sessions[0].CourtSlot.StartTime;
            var (canCancel, refundPercent, policyTier) = BookingCancelPolicy.Evaluate(first - now, true, false);
            if (!canCancel)
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = $"Gói đặt sân định kỳ chỉ hủy được toàn bộ và phải trước buổi đầu tiên ({PlayTime(first)}) ít nhất {PackageCancelWindow.TotalHours:0}h. Đã quá thời hạn hủy gói.",
                    Data = null
                };

            string refundStatus = refundPercent > 0 ? "REFUNDED" : "NO_REFUND_LATE_CANCEL";
            string fullReason = $"Hủy gói định kỳ: {reason}";

            decimal refunded = 0, penalty = 0;
            foreach (var s in sessions)
            {
                var log = new BookingCancellation { Id = Guid.NewGuid(), BookingId = s.Id, CancelledBy = userId, Reason = fullReason.Length > 500 ? fullReason[..500] : fullReason, PolicyTier = policyTier };
                _context.BookingCancellations.Add(log);
                log.RefundAmount = await BookingPayoutHelper.RefundAsync(_context, _walletRepo, _configuration, s, Math.Round(s.TotalAmount * refundPercent / 100m, 0), refundStatus);
                log.PenaltyAmount = Math.Max(0, s.PaidAmount - s.RefundedAmount);
                refunded += log.RefundAmount;
                penalty += log.PenaltyAmount;
                s.Status = BookingStatus.CANCELLED;
                await BookingSlotRelease.ReleaseAsync(_context, s, CourtSlotStatus.Available);
            }
            var ban = await ApplyCancelBanAsync(userId, policyTier, now);
            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();

            var info = await GetBookingNotifyInfoAsync(sessions[0].Id);
            if (info != null && info.OwnerId != userId)
                await NotifyBookingAsync(info.OwnerId, "Khách đã hủy gói đặt sân định kỳ",
                    $"{info.HostName} đã hủy gói {sessions.Count} buổi tại {info.FacilityName} - {info.CourtName} (buổi đầu tiên {PlayTime(info.StartTime)}). Lý do: {reason}. Các ca đã được mở lại.", sessions[0].Id);
            await NotifyCancelBanAsync(userId, ban, sessions[0].Id);

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Đã hủy cả gói định kỳ ({sessions.Count} buổi). Hoàn tiền {refundPercent:0}%: {refunded:N0} Điểm."
                    + (penalty > 0 ? $" Phí hủy: {penalty:N0} Điểm." : "") + BanMessage(ban),
                Data = new
                {
                    bookingId = booking.Id,
                    recurringGroupId = booking.RecurringGroupId,
                    cancelledBookingIds = sessions.Select(s => s.Id).ToList(),
                    status = BookingStatus.CANCELLED.ToString(),
                    reason,
                    refundStatus,
                    refundPercent,
                    policyTier,
                    refundAmount = refunded,
                    penaltyAmount = penalty,
                    bookingBannedUntil = ban?.BannedUntil
                }
            };
        }

        private sealed record CancelBanResult(DateTimeOffset BannedUntil, decimal FairPlayApplied, bool IsRepeat, int CancelCount, int LateCancelCount);

        /// <summary>
        /// Đếm lượt tự hủy của người đặt trong 30 ngày (gói định kỳ tính 1 lượt; chỉ tính các lượt sau lần bị cấm trước, kể cả lượt đang hủy).
        /// Từ 3 lượt hủy muộn (đơn đã xác nhận, dưới 7 ngày) hoặc từ 5 lượt bất kể -> cấm đặt sân 7 ngày, trừ 15 điểm Fair Play.
        /// Bị cấm lại trong vòng 90 ngày kể từ lần trước -> tạo ticket cho Admin xem xét khóa tài khoản. Chưa SaveChanges
        /// </summary>
        private async Task<CancelBanResult?> ApplyCancelBanAsync(Guid userId, string currentTier, DateTimeOffset now)
        {
            var account = await _context.Accounts.FirstOrDefaultAsync(a => a.Id == userId);
            if (account == null || (account.BookingBannedUntil.HasValue && account.BookingBannedUntil > now)) return null;

            var prevBanStart = account.BookingBannedUntil?.Subtract(BookingCancelPolicy.BanDuration);
            var (total, late) = await CountRecentCancelsAsync(userId, now, prevBanStart);
            total += 1;
            if (BookingCancelPolicy.IsLateTier(currentTier)) late += 1;
            if (late < BookingCancelPolicy.LateCancelThreshold && total < BookingCancelPolicy.AnyCancelThreshold) return null;

            account.BookingBannedUntil = now.Add(BookingCancelPolicy.BanDuration);
            var applied = await FairPlayRules.ApplyAsync(_context, userId, BookingCancelPolicy.BanPenalty, FairPlayRules.SourceCancel,
                $"Hủy đặt sân liên tục ({total} lượt hủy, {late} lượt hủy {CancelBanCountLabel}) - cấm đặt sân {BookingCancelPolicy.BanDuration.TotalDays:0} ngày");

            bool isRepeat = prevBanStart.HasValue && prevBanStart > now - BookingCancelPolicy.RepeatWindow;
            if (isRepeat)
                _context.SystemReports.Add(new Repositories.Entities.System.SystemReport
                {
                    Id = Guid.NewGuid(), ReporterId = Repositories.Entities.Identities.SystemAccount.Id, TargetType = ReportTargetType.USER, TargetUserId = userId,
                    Reason = "Tái phạm hủy đặt sân liên tục",
                    Description = $"Hệ thống tự tạo: người dùng bị cấm đặt sân lần 2 trong {BookingCancelPolicy.RepeatWindow.TotalDays:0} ngày (lần trước từ {VietnamTime.Format(prevBanStart!.Value)}). "
                        + $"Lần này: {total} lượt hủy, {late} lượt hủy {CancelBanCountLabel}. Đã tự cấm đặt sân đến {VietnamTime.Format(account.BookingBannedUntil.Value)}. "
                        + "Admin xem xét khóa tài khoản (IsActive = false).",
                    Status = ReportStatus.PENDING
                });
            return new CancelBanResult(account.BookingBannedUntil.Value, applied, isRepeat, total, late);
        }

        /// <summary>vd "dưới 7 ngày trong 30 ngày"</summary>
        private static string CancelBanCountLabel =>
            $"dưới {BookingCancelPolicy.FullRefundBefore.TotalDays:0} ngày trong {BookingCancelPolicy.CountWindow.TotalDays:0} ngày";

        /// <summary>Số lượt tự hủy (đã lưu) trong 30 ngày, chỉ tính sau mốc bị cấm lần trước: (tổng, hủy muộn dưới 7 ngày)</summary>
        private async Task<(int Total, int Late)> CountRecentCancelsAsync(Guid userId, DateTimeOffset now, DateTimeOffset? prevBanStart)
        {
            var since = now - BookingCancelPolicy.CountWindow;
            if (prevBanStart.HasValue && prevBanStart > since) since = prevBanStart.Value;
            var rows = await _context.BookingCancellations.AsNoTracking()
                .Where(c => c.CancelledBy == userId && c.PolicyTier != null && c.CreatedAt > since)
                .Select(c => new { Key = c.Booking.RecurringGroupId ?? c.BookingId, c.PolicyTier })
                .ToListAsync();
            var tiers = rows.GroupBy(r => r.Key).Select(g => g.First().PolicyTier).ToList();
            return (tiers.Count, tiers.Count(BookingCancelPolicy.IsLateTier));
        }

        private async Task NotifyCancelBanAsync(Guid userId, CancelBanResult? ban, Guid bookingId)
        {
            if (ban == null) return;
            await NotifyBookingAsync(userId, "Tạm khóa quyền đặt sân",
                $"Bạn đã hủy {ban.CancelCount} đơn đặt sân trong {BookingCancelPolicy.CountWindow.TotalDays:0} ngày ({ban.LateCancelCount} đơn hủy dưới {BookingCancelPolicy.FullRefundBefore.TotalDays:0} ngày trước giờ chơi). "
                + $"Quyền đặt sân bị tạm khóa đến {VietnamTime.Format(ban.BannedUntil)}"
                + (ban.FairPlayApplied != 0 ? $" và bị trừ {Math.Abs(ban.FairPlayApplied):0.##} điểm Fair Play." : ".")
                + (ban.IsRepeat ? $" Đây là lần vi phạm thứ 2 trong {BookingCancelPolicy.RepeatWindow.TotalDays:0} ngày, tài khoản đã được chuyển Quản trị viên xem xét." : ""), bookingId);
        }

        private static string BanMessage(CancelBanResult? ban) => ban == null ? ""
            : $" Bạn đã hủy đơn quá nhiều lần nên bị tạm khóa quyền đặt sân đến {VietnamTime.Format(ban.BannedUntil)}.";

        public async Task<ApiResponse<object?>> GetCancelPreviewAsync(Guid bookingId, Guid userId)
        {
            var booking = await _context.Bookings.AsNoTracking().Include(b => b.CourtSlot)
                .FirstOrDefaultAsync(b => b.Id == bookingId);
            if (booking == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };
            if (booking.HostId != userId)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ người tạo đơn (Host) mới có quyền hủy đặt sân", Data = null };

            var now = DateTimeOffset.UtcNow;
            var bannedUntil = await _context.Accounts.AsNoTracking().Where(a => a.Id == userId).Select(a => a.BookingBannedUntil).FirstOrDefaultAsync();
            var (cancelCount30d, _) = await CountRecentCancelsAsync(userId, now, null);

            bool isWalkIn = BookingPayoutHelper.IsWalkIn(booking.DynamicQRCode);
            string? blockReason = null;
            if (isWalkIn) blockReason = WalkInSelfCancelMessage;
            else if (booking.Status == BookingStatus.CANCELLED) blockReason = "Đơn đặt sân này đã được hủy trước đó";
            else if (booking.Status == BookingStatus.CHECKED_IN) blockReason = "Đơn đặt sân đã check-in, không thể hủy";
            else if (booking.CourtSlot.StartTime <= now) blockReason = "Ca sân đã bắt đầu hoặc đã kết thúc, không thể hủy đơn đặt sân";
            else if (await _context.LfgCards.AnyAsync(c => c.BookingId == bookingId && !c.IsDeleted && c.Status != LfgCardStatus.CANCELLED))
                blockReason = "Đơn đặt sân đang dùng cho kèo LFG, vui lòng hủy qua kèo";

            // Gói định kỳ: hủy cả gói, mức hoàn tính theo buổi đầu tiên
            var sessions = booking.RecurringGroupId.HasValue
                ? await _context.Bookings.AsNoTracking()
                    .Where(b => b.RecurringGroupId == booking.RecurringGroupId && !b.IsDeleted && b.Status != BookingStatus.CANCELLED)
                    .Select(b => new { b.TotalAmount, b.CourtSlot.StartTime }).ToListAsync()
                : new[] { new { booking.TotalAmount, booking.CourtSlot.StartTime } }.ToList();
            var startTime = sessions.Count > 0 ? sessions.Min(s => s.StartTime) : booking.CourtSlot.StartTime;
            var (canCancel, refundPercent, policyTier) = BookingCancelPolicy.Evaluate(startTime - now, booking.RecurringGroupId.HasValue, booking.Status == BookingStatus.PENDING);
            if (!canCancel && blockReason == null)
                blockReason = $"Gói đặt sân định kỳ phải hủy trước buổi đầu tiên ít nhất {PackageCancelWindow.TotalHours:0}h";

            decimal total = sessions.Sum(s => s.TotalAmount);
            decimal refundAmount = isWalkIn ? 0m : sessions.Sum(s => Math.Round(s.TotalAmount * refundPercent / 100m, 0));

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = blockReason ?? "Success",
                Data = new
                {
                    bookingId = booking.Id,
                    recurringGroupId = booking.RecurringGroupId,
                    canCancel = blockReason == null,
                    refundPercent,
                    refundAmount,
                    retainedAmount = isWalkIn ? 0m : total - refundAmount,
                    policyTier,
                    // Hủy có hoàn tiền thì voucher của đơn được trả lại cho khách
                    voucherWillBeReturned = booking.VoucherId != null && !isWalkIn && refundPercent > 0,
                    cancelCount30d,
                    bookingBannedUntil = bannedUntil.HasValue && bannedUntil > now ? bannedUntil : null
                }
            };
        }

        public async Task<ApiResponse<IEnumerable<BookingSummaryResponse>>> GetMyBookingsAsync(Guid userId, string? status)
        {
            var query = _context.Bookings
                .AsNoTracking()
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Category)
                .Include(b => b.Participants.Where(p => !p.IsDeleted))
                .Where(b => b.HostId == userId || b.Participants.Any(p => p.UserId == userId && !p.IsDeleted));

            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<BookingStatus>(status.Trim(), true, out var parsedStatus))
                    return new ApiResponse<IEnumerable<BookingSummaryResponse>> { StatusCode = 400, Message = "Trạng thái không hợp lệ. Hỗ trợ: PENDING, PAID, CHECKED_IN, CANCELLED", Data = null };
                query = query.Where(b => b.Status == parsedStatus);
            }

            var bookings = await query.OrderByDescending(b => b.CreatedAt).ToListAsync();

            var result = MapBookingSummaries(bookings, userId);

            return new ApiResponse<IEnumerable<BookingSummaryResponse>>
            {
                StatusCode = 200,
                Message = result.Count == 0 ? "Bạn chưa có đơn đặt sân nào" : "Success",
                Data = result
            };
        }

        public async Task<ApiResponse<IEnumerable<BookingSummaryResponse>>> GetUpcomingBookingsAsync(Guid userId)
        {
            var now = DateTimeOffset.UtcNow;

            var bookings = await _context.Bookings
                .AsNoTracking()
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Category)
                .Include(b => b.Participants.Where(p => !p.IsDeleted))
                .Where(b => (b.HostId == userId || b.Participants.Any(p => p.UserId == userId && !p.IsDeleted))
                            && b.Status != BookingStatus.CANCELLED
                            && b.CourtSlot.EndTime >= now)
                .OrderBy(b => b.CourtSlot.StartTime)
                .ToListAsync();

            var result = MapBookingSummaries(bookings, userId);

            return new ApiResponse<IEnumerable<BookingSummaryResponse>>
            {
                StatusCode = 200,
                Message = result.Count == 0 ? "Bạn không có lịch đặt sân nào sắp tới" : "Success",
                Data = result
            };
        }

        private static List<BookingSummaryResponse> MapBookingSummaries(List<Booking> bookings, Guid userId)
        {
            return bookings.Select(b =>
            {
                var myPart = b.Participants.FirstOrDefault(p => p.UserId == userId);
                var court = b.CourtSlot.Court;
                return new BookingSummaryResponse
                {
                    BookingId = b.Id,
                    RecurringGroupId = b.RecurringGroupId,
                    MyRole = b.HostId == userId ? "Host" : "Participant",
                    BookingStatus = b.Status.ToString(),
                    IsNoShow = b.IsNoShow,
                    FacilityName = court.Facility.Name,
                    FacilityAddress = court.Facility.StreetAddress,
                    CourtName = court.Name,
                    SportName = court.Category?.Name,
                    StartTime = b.CourtSlot.StartTime,
                    EndTime = b.CourtSlot.EndTime,
                    TotalAmount = b.TotalAmount,
                    MyAmount = myPart?.AmountContributed ?? 0,
                    MyPaymentStatus = myPart?.PaymentStatus.ToString() ?? PaymentStatus.PAID.ToString(),
                    ParticipantCount = b.Participants.Select(p => p.UserId).Distinct().Count(),
                    IsWalkIn = ParseWalkInMetadata(b.DynamicQRCode).IsWalkIn,
                    PaymentDeadline = b.Status == BookingStatus.PENDING && b.PaymentDeadline.HasValue ? VietnamTime.ToVietnam(b.PaymentDeadline.Value) : null,
                    CreatedAt = b.CreatedAt
                };
            }).ToList();
        }

        public Task<ApiResponse<BookingDetailResponse?>> GetBookingDetailAsync(Guid userId, Guid bookingId, bool asOwner = false) =>
            BuildBookingDetailAsync(userId, bookingId, asOwner, asAdmin: false);

        /// <summary>Chi tiết đơn dùng chung cho người chơi, chủ sân (asOwner) và Admin (asAdmin: bỏ kiểm tra quyền, myRole = Admin, có SĐT người chơi kèo)</summary>
        private async Task<ApiResponse<BookingDetailResponse?>> BuildBookingDetailAsync(Guid userId, Guid bookingId, bool asOwner, bool asAdmin)
        {
            var booking = await _context.Bookings
                .AsNoTracking()
                .Include(b => b.Host)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Category)
                .Include(b => b.Participants.Where(p => !p.IsDeleted)).ThenInclude(p => p.User)
                .FirstOrDefaultAsync(b => b.Id == bookingId);

            if (booking == null)
                return new ApiResponse<BookingDetailResponse?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

            var court = booking.CourtSlot.Court;
            bool isHost = booking.HostId == userId;
            bool isParticipant = booking.Participants.Any(p => p.UserId == userId);
            bool isFacilityOwner = court.Facility.OwnerId == userId;

            if (!asAdmin && !isHost && !isParticipant && !isFacilityOwner)
                return new ApiResponse<BookingDetailResponse?> { StatusCode = 403, Message = "Bạn không có quyền xem đơn đặt sân này", Data = null };

            var cancel = await _context.Set<BookingCancellation>()
                .AsNoTracking()
                .Where(c => c.BookingId == bookingId)
                .OrderByDescending(c => c.CreatedAt)
                .FirstOrDefaultAsync();

            var walkIn = ParseWalkInMetadata(booking.DynamicQRCode);
            string displayHostName = walkIn.IsWalkIn && !string.IsNullOrWhiteSpace(walkIn.CustomerName)
                ? walkIn.CustomerName
                : booking.Host.FullName;
            string? displayHostPhone = walkIn.IsWalkIn && !string.IsNullOrWhiteSpace(walkIn.CustomerPhone)
                ? walkIn.CustomerPhone
                : booking.Host.Phone;

            // Màn chủ sân: chủ cơ sở luôn là CourtOwner (đơn tại quầy của khách không tài khoản có HostId = chủ sân)
            string myRole = asAdmin ? "Admin" : asOwner && isFacilityOwner ? "CourtOwner" : isHost ? "Host" : (isParticipant ? "Participant" : "CourtOwner");

            // Dòng góp tiền không vé của người chơi kèo LFG không phải người tham gia đơn: họ nằm ở detail.Lfg
            var lfgShareUserIds = await LfgShareUserIdsAsync(new[] { booking.Id });
            var ticketParticipants = booking.Participants.Where(p => !IsLfgShareRow(p, lfgShareUserIds)).ToList();
            var participantIds = ticketParticipants.Select(p => p.Id).ToList();
            var logs = (await _context.CheckInLogs.AsNoTracking()
                    .Where(l => !l.IsDeleted && l.BookingParticipantId != null && participantIds.Contains(l.BookingParticipantId.Value))
                    .Select(l => new { ParticipantId = l.BookingParticipantId!.Value, l.CheckedInAt, l.CheckedOutAt, l.CheckOutType })
                    .ToListAsync())
                .GroupBy(l => l.ParticipantId).ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.CheckedInAt).First());

            var detail = new BookingDetailResponse
            {
                BookingId = booking.Id,
                RecurringGroupId = booking.RecurringGroupId,
                OriginalAmount = booking.OriginalAmount,
                DiscountType = booking.DiscountType,
                VoucherId = booking.VoucherId,
                VoucherDiscountAmount = booking.DiscountAmount,
                VoucherReturned = booking.DiscountAmount > 0 && booking.VoucherId == null,
                BookingStatus = booking.Status.ToString(),
                IsNoShow = booking.IsNoShow,
                MyRole = myRole,
                IsWalkIn = walkIn.IsWalkIn,
                CustomerNote = walkIn.Note,
                HostId = booking.HostId,
                HostName = displayHostName,
                HostPhone = displayHostPhone,
                FacilityId = court.FacilityId,
                FacilityName = court.Facility.Name,
                FacilityAddress = court.Facility.StreetAddress,
                CourtId = court.Id,
                CourtName = court.Name,
                SportName = court.Category?.Name,
                CourtSlotId = booking.CourtSlotId,
                StartTime = booking.CourtSlot.StartTime,
                EndTime = booking.CourtSlot.EndTime,
                TotalAmount = booking.TotalAmount,
                PaidAmount = booking.Participants.Where(p => !p.IsDeleted && (p.PaymentStatus == PaymentStatus.PAID || p.PaymentStatus == PaymentStatus.HELD || p.PaymentStatus == PaymentStatus.RELEASED)).Sum(p => p.AmountContributed),
                PendingAmount = booking.Participants.Where(p => !p.IsDeleted && p.PaymentStatus == PaymentStatus.PENDING).Sum(p => p.AmountContributed),
                PaymentDeadline = booking.Status == BookingStatus.PENDING && booking.PaymentDeadline.HasValue ? VietnamTime.ToVietnam(booking.PaymentDeadline.Value) : null,
                CreatedAt = booking.CreatedAt,
                Participants = ticketParticipants
                    .OrderByDescending(p => p.UserId == booking.HostId)
                    .Select(p => new BookingParticipantResponse
                    {
                        UserId = p.UserId,
                        FullName = walkIn.IsWalkIn && p.UserId == booking.HostId ? displayHostName : p.User.FullName,
                        Phone = walkIn.IsWalkIn && p.UserId == booking.HostId ? displayHostPhone : p.User.Phone,
                        AvatarUrl = p.User.AvatarUrl,
                        IsHost = p.UserId == booking.HostId,
                        AmountContributed = p.AmountContributed,
                        PaymentStatus = p.PaymentStatus.ToString(),
                        IsCheckedIn = p.IsCheckedIn,
                        CheckedInAt = logs.TryGetValue(p.Id, out var log) ? VietnamTime.ToVietnam(log.CheckedInAt) : null,
                        IsLate = log != null && log.CheckedInAt > booking.CourtSlot.StartTime + FairPlayRules.LateAfter,
                        CheckedOutAt = log?.CheckedOutAt is DateTimeOffset outAt ? VietnamTime.ToVietnam(outAt) : null,
                        CheckOutType = log?.CheckOutType?.ToString()
                    }).ToList(),
                Cancellation = cancel == null ? null : new BookingCancellationInfo
                {
                    Reason = cancel.Reason,
                    RefundAmount = cancel.RefundAmount,
                    PenaltyAmount = cancel.PenaltyAmount,
                    CancelledAt = cancel.CreatedAt
                }
            };
            detail.Lfg = await LoadLfgInfoAsync(booking.Id, includePhone: isFacilityOwner || asAdmin, startTime: booking.CourtSlot.StartTime);
            await FillOwnerActionsAsync(detail, booking, ticketParticipants, isFacilityOwner && !asAdmin);

            return new ApiResponse<BookingDetailResponse?> { StatusCode = 200, Message = "Success", Data = detail };
        }

        /// <summary>Thông tin kèo LFG của đơn đặt sân để chủ sân / Admin biết ai sẽ đến sân. SĐT chỉ trả về khi includePhone</summary>
        private async Task<BookingLfgInfo?> LoadLfgInfoAsync(Guid bookingId, bool includePhone, DateTimeOffset? startTime = null)
        {
            var card = await _context.LfgCards.AsNoTracking()
                .Where(c => c.BookingId == bookingId && !c.IsDeleted)
                .OrderByDescending(c => c.CreatedAt)
                .FirstOrDefaultAsync();
            if (card == null) return null;

            var participants = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.LfgCardId == card.Id && !p.IsDeleted && p.UserId != null)
                .OrderByDescending(p => p.Status == LfgParticipantStatus.ACCEPTED)
                .ThenBy(p => p.JoinedAt)
                .Select(p => new BookingLfgParticipantInfo
                {
                    UserId = p.UserId!.Value,
                    FullName = p.User!.FullName,
                    Phone = includePhone ? p.User.Phone : null,
                    AvatarUrl = p.User.AvatarUrl,
                    Status = p.Status.ToString(),
                    PaymentStatus = p.PaymentStatus.ToString(),
                    AmountPaid = p.AmountPaid,
                    IsCheckedIn = p.IsCheckedIn,
                    JoinedAt = p.JoinedAt,
                    CheckedInAt = _context.CheckInLogs.Where(l => l.LfgParticipantId == p.Id && !l.IsDeleted)
                        .OrderByDescending(l => l.CheckedInAt).Select(l => (DateTimeOffset?)l.CheckedInAt).FirstOrDefault(),
                    CheckedOutAt = _context.CheckInLogs.Where(l => l.LfgParticipantId == p.Id && !l.IsDeleted)
                        .OrderByDescending(l => l.CheckedInAt).Select(l => l.CheckedOutAt).FirstOrDefault()
                })
                .ToListAsync();
            foreach (var p in participants)
            {
                p.IsLate = startTime.HasValue && p.CheckedInAt > startTime.Value + FairPlayRules.LateAfter;
                if (p.CheckedInAt.HasValue) p.CheckedInAt = VietnamTime.ToVietnam(p.CheckedInAt.Value);
                if (p.CheckedOutAt.HasValue) p.CheckedOutAt = VietnamTime.ToVietnam(p.CheckedOutAt.Value);
            }

            return new BookingLfgInfo
            {
                LfgCardId = card.Id,
                Status = card.Status.ToString(),
                TotalSlots = card.TotalSlots,
                RemainingSlots = card.SlotsNeeded,
                PricePerPerson = card.PricePerPerson,
                RequireApproval = card.RequireApproval,
                AcceptedCount = participants.Count(p => p.Status == nameof(LfgParticipantStatus.ACCEPTED)),
                CheckedInCount = participants.Count(p => p.IsCheckedIn),
                CancelReason = card.CancelReason,
                Participants = participants
            };
        }

        /// <summary>(bookingId, userId) của người chơi kèo LFG (không phải chủ kèo) trên các đơn: có thể có dòng góp tiền không vé trong đơn</summary>
        private async Task<HashSet<(Guid BookingId, Guid UserId)>> LfgShareUserIdsAsync(IEnumerable<Guid> bookingIds)
        {
            var ids = bookingIds.ToList();
            return (await _context.LfgParticipants.AsNoTracking()
                    .Where(p => ids.Contains(p.LfgCard.BookingId) && !p.IsDeleted && p.UserId != null && p.UserId != p.LfgCard.HostId)
                    .Select(p => new { p.LfgCard.BookingId, UserId = p.UserId!.Value })
                    .ToListAsync())
                .Select(x => (x.BookingId, x.UserId)).ToHashSet();
        }

        /// <summary>Dòng góp tiền không vé do LfgEscrowHelper.ReleaseAsync thêm khi người chơi kèo check-in (không phải người tham gia đơn)</summary>
        private static bool IsLfgShareRow(BookingParticipant p, HashSet<(Guid BookingId, Guid UserId)> lfgShareUserIds) =>
            string.IsNullOrEmpty(p.QrCode) && lfgShareUserIds.Contains((p.BookingId, p.UserId));

        /// <summary>
        /// Giờ mở check-in, giờ kết thúc ca sớm và các cờ nút của màn chủ sân (cùng luật với điểm danh / kết thúc ca / hủy đơn).
        /// Cờ chỉ bật cho chủ cơ sở
        /// </summary>
        private async Task FillOwnerActionsAsync(BookingDetailResponse detail, Booking booking, List<BookingParticipant> ticketParticipants, bool isFacilityOwner)
        {
            var start = booking.CourtSlot.StartTime;
            var end = booking.CourtSlot.EndTime;
            var opensAt = start - TimeSpan.FromMinutes(await PlatformSettings.GetCheckInOpenBeforeMinutesAsync(_context));
            detail.CheckInOpensAt = VietnamTime.ToVietnam(opensAt);

            var bookingId = booking.Id;
            var sessionLogs = _context.CheckInLogs.AsNoTracking().Where(c => !c.IsDeleted
                && ((c.BookingParticipantId != null && c.BookingParticipant!.BookingId == bookingId)
                    || (c.LfgParticipantId != null && c.LfgParticipant!.LfgCard.BookingId == bookingId)));
            var endedAt = await sessionLogs.Where(c => c.CheckOutType == CheckOutType.OWNER).Select(c => c.CheckedOutAt).MinAsync();
            detail.SessionEndedAt = endedAt.HasValue ? VietnamTime.ToVietnam(endedAt.Value) : null;
            detail.ActualEndAt = booking.ActualEndAt.HasValue ? VietnamTime.ToVietnam(booking.ActualEndAt.Value) : null;
            detail.OvertimeMinutes = booking.OvertimeMinutes;
            detail.OvertimeFee = booking.OvertimeFee;
            detail.OvertimeSource = booking.OvertimeSource;
            if (!isFacilityOwner) return;

            var now = DateTimeOffset.UtcNow;
            bool active = booking.Status is BookingStatus.PAID or BookingStatus.CHECKED_IN;
            bool someoneWaiting = ticketParticipants.Any(p => !p.IsCheckedIn && p.PaymentStatus != PaymentStatus.REFUNDED)
                || (detail.Lfg != null && detail.Lfg.Status != nameof(LfgCardStatus.CANCELLED)
                    && detail.Lfg.Participants.Any(p => p.Status == nameof(LfgParticipantStatus.ACCEPTED) && !p.IsCheckedIn));
            detail.CanCheckIn = active && endedAt == null && now >= opensAt && now <= end && someoneWaiting;
            detail.CanEndSession = booking.Status != BookingStatus.CANCELLED && now >= start && now < end
                && await sessionLogs.AnyAsync(c => c.CheckedOutAt == null);
            detail.CanRecordOvertime = booking.Status != BookingStatus.CANCELLED && booking.OvertimeSource != BookingOvertime.SourceQr
                && now >= end && now <= end + BookingOvertime.OwnerRecordWindow && await sessionLogs.AnyAsync();
            detail.CanCancel = booking.Status != BookingStatus.CANCELLED && (detail.IsWalkIn
                ? end > now
                : start > now && booking.Status != BookingStatus.CHECKED_IN && booking.SettledAt == null);
        }

        /// <summary>Khóa ký mã QR động: Qr:SigningKey, không có thì dùng Jwt:Key</summary>
        internal static string QrSigningKey(IConfiguration configuration) =>
            configuration["Qr:SigningKey"] ?? configuration["Jwt:Key"] ?? throw new InvalidOperationException("Thiếu cấu hình Jwt:Key");

        public async Task<ApiResponse<string?>> GetDynamicQrTicketAsync(Guid userId, Guid bookingId)
        {
            var booking = await _context.Bookings
                .Include(b => b.Participants)
                .FirstOrDefaultAsync(b => b.Id == bookingId);

            if (booking == null)
                return new ApiResponse<string?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

            if (booking.Status == BookingStatus.CANCELLED)
                return new ApiResponse<string?> { StatusCode = 400, Message = "Đơn đặt sân đã bị hủy, không thể lấy vé QR", Data = null };
            if (booking.Status == BookingStatus.PENDING)
                return new ApiResponse<string?> { StatusCode = 400, Message = "Đơn chia tiền chưa góp đủ, vé QR sẽ có khi mọi người trả đủ", Data = null };

            var participant = booking.Participants.FirstOrDefault(p => p.UserId == userId && !p.IsDeleted);
            if (participant == null)
                return new ApiResponse<string?> { StatusCode = 403, Message = "Bạn không có tên trong danh sách tham gia đơn đặt sân này", Data = null };

            if (string.IsNullOrWhiteSpace(participant.QrCode))
            {
                // Dòng góp tiền của người chơi kèo LFG (thêm khi check-in kèo): không cấp vé đơn, tránh check-in 2 lần
                var lfgCardId = await LfgShareCardIdAsync(booking.Id, booking.HostId, userId);
                if (lfgCardId.HasValue)
                    return new ApiResponse<string?> { StatusCode = 400, Message = $"Bạn tham gia kèo LFG của đơn này, hãy dùng vé kèo: GET /api/v1/lfgs/{lfgCardId}/qr-ticket", Data = null };

                participant.QrCode = QrTokens.New(QrTokens.BookingPrefix);
                _context.BookingParticipants.Update(participant);
                await _context.SaveChangesAsync();
            }

            // Mã tĩnh ngẫu nhiên cố định theo vé; trạng thái vé do BE tra khi quét
            string dynamicQr = participant.QrCode!;
            return new ApiResponse<string?> { StatusCode = 200, Message = "Success", Data = dynamicQr };
        }

        /// <summary>
        /// Kèo LFG mà người này tham gia (không phải chủ kèo) trên đơn sân: dòng góp tiền không vé của họ trong đơn
        /// do LfgEscrowHelper.ReleaseAsync thêm khi check-in kèo, không phải người tham gia đơn thật
        /// </summary>
        private Task<Guid?> LfgShareCardIdAsync(Guid bookingId, Guid hostId, Guid userId) =>
            userId == hostId ? Task.FromResult<Guid?>(null)
            : _context.LfgParticipants.AsNoTracking()
                .Where(p => p.LfgCard.BookingId == bookingId && p.UserId == userId && !p.IsDeleted)
                .Select(p => (Guid?)p.LfgCardId).FirstOrDefaultAsync();

        // =========================================================================
        // PHẦN 2: ROLE COURTOWNER (QUẢN LÝ ĐẶT SÂN, WALK-IN, HỦY SÂN & CHECK-IN)
        // =========================================================================

        /// <summary>Đếm số đơn theo trạng thái và doanh thu đơn còn hiệu lực (PAID / CHECKED_IN) trên DB</summary>
        private static async Task<(int Total, decimal ActiveRevenue, int Paid, int CheckedIn, int Cancelled)> CountByStatusAsync(IQueryable<Booking> query)
        {
            var rows = await query.GroupBy(b => b.Status)
                .Select(g => new { Status = g.Key, Count = g.Count(), Amount = g.Sum(b => b.TotalAmount) })
                .ToListAsync();
            int Count(BookingStatus s) => rows.Where(r => r.Status == s).Sum(r => r.Count);
            return (rows.Sum(r => r.Count),
                rows.Where(r => r.Status == BookingStatus.PAID || r.Status == BookingStatus.CHECKED_IN).Sum(r => r.Amount),
                Count(BookingStatus.PAID), Count(BookingStatus.CHECKED_IN), Count(BookingStatus.CANCELLED));
        }

        public async Task<ApiResponse<OwnerBookingListResponse>> GetOwnerBookingsAsync(Guid ownerId, OwnerBookingFilterRequest filter)
        {
            filter ??= new OwnerBookingFilterRequest();
            int page = filter.Page <= 0 ? 1 : filter.Page;
            int pageSize = filter.PageSize <= 0 ? 20 : Math.Min(filter.PageSize, 100);

            if (filter.FacilityId.HasValue)
            {
                var facility = await _context.Facilities.AsNoTracking().FirstOrDefaultAsync(f => f.Id == filter.FacilityId.Value);
                if (facility == null)
                    return new ApiResponse<OwnerBookingListResponse> { StatusCode = 404, Message = "Không tìm thấy cơ sở thể thao", Data = null };
                if (facility.OwnerId != ownerId)
                    return new ApiResponse<OwnerBookingListResponse> { StatusCode = 403, Message = "Bạn không có quyền xem đơn đặt sân của cơ sở này", Data = null };
            }

            var query = _context.Bookings
                .AsNoTracking()
                .Where(b => b.CourtSlot.Court.Facility.OwnerId == ownerId);

            if (filter.FacilityId.HasValue)
            {
                query = query.Where(b => b.CourtSlot.Court.FacilityId == filter.FacilityId.Value);
            }

            if (filter.CourtId.HasValue)
            {
                query = query.Where(b => b.CourtSlot.CourtId == filter.CourtId.Value);
            }

            if (filter.Date.HasValue)
            {
                var startDay = VietnamTime.StartOfDayUtc(filter.Date.Value);
                var endDay = startDay.AddDays(1);
                query = query.Where(b => b.CourtSlot.StartTime >= startDay && b.CourtSlot.StartTime < endDay);
            }
            else
            {
                if (filter.DateFrom.HasValue)
                {
                    var fromUtc = VietnamTime.StartOfDayUtc(filter.DateFrom.Value);
                    query = query.Where(b => b.CourtSlot.StartTime >= fromUtc);
                }
                if (filter.DateTo.HasValue)
                {
                    var toUtc = VietnamTime.StartOfDayUtc(filter.DateTo.Value.Date.AddDays(1));
                    query = query.Where(b => b.CourtSlot.StartTime < toUtc);
                }
            }

            BookingStatus? statusFilter = null;
            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                if (!Enum.TryParse<BookingStatus>(filter.Status.Trim(), true, out var parsedStatus))
                    return new ApiResponse<OwnerBookingListResponse> { StatusCode = 400, Message = "Trạng thái lọc không hợp lệ (PENDING, PAID, CHECKED_IN, CANCELLED)", Data = null };
                statusFilter = parsedStatus;
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                string kw = filter.Search.Trim().ToLower();
                query = query.Where(b =>
                    b.Host.FullName.ToLower().Contains(kw) ||
                    (b.Host.Phone != null && b.Host.Phone.ToLower().Contains(kw)) ||
                    (b.DynamicQRCode != null && b.DynamicQRCode.ToLower().Contains(kw)) ||
                    b.Id.ToString().ToLower().Contains(kw));
            }

            // Ô đếm theo trạng thái + doanh thu: theo mọi bộ lọc trừ status (số trên tab không đổi khi chuyển tab)
            var (statsTotal, totalActiveRevenue, paidCount, checkedInCount, cancelledCount) = await CountByStatusAsync(query);
            int pendingCount = statsTotal - paidCount - checkedInCount - cancelledCount;
            if (statusFilter.HasValue)
                query = query.Where(b => b.Status == statusFilter.Value);
            int totalCount = statusFilter.HasValue ? await query.CountAsync() : statsTotal;

            var pagedBookings = await query
                .Include(b => b.Host)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Category)
                .Include(b => b.Participants.Where(p => !p.IsDeleted))
                .OrderByDescending(b => b.CourtSlot.StartTime)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .AsSplitQuery()
                .ToListAsync();

            // Người chơi kèo LFG không tính vào số người của đơn (họ có vé kèo riêng): đếm riêng theo kèo
            var pageIds = pagedBookings.Select(b => b.Id).ToList();
            var lfgShareUserIds = await LfgShareUserIdsAsync(pageIds);
            var lfgStats = (await _context.LfgCards.AsNoTracking()
                    .Where(c => pageIds.Contains(c.BookingId) && !c.IsDeleted)
                    .Select(c => new
                    {
                        c.Id, c.BookingId, c.CreatedAt,
                        Accepted = c.Participants.Count(p => !p.IsDeleted && p.Status == LfgParticipantStatus.ACCEPTED),
                        CheckedIn = c.Participants.Count(p => !p.IsDeleted && p.IsCheckedIn)
                    }).ToListAsync())
                .GroupBy(c => c.BookingId).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.CreatedAt).First());

            var items = pagedBookings.Select(b =>
            {
                var walkIn = ParseWalkInMetadata(b.DynamicQRCode);
                var court = b.CourtSlot.Court;
                var ticketParticipants = b.Participants.Where(p => !IsLfgShareRow(p, lfgShareUserIds)).ToList();
                var lfg = lfgStats.GetValueOrDefault(b.Id);
                return new OwnerBookingSummaryResponse
                {
                    BookingId = b.Id,
                    BookingStatus = b.Status.ToString(),
                    IsNoShow = b.IsNoShow,
                    IsWalkIn = walkIn.IsWalkIn,
                    FacilityId = court.FacilityId,
                    FacilityName = court.Facility.Name,
                    CourtId = court.Id,
                    CourtName = court.Name,
                    SportName = court.Category?.Name,
                    CourtSlotId = b.CourtSlotId,
                    StartTime = b.CourtSlot.StartTime,
                    EndTime = b.CourtSlot.EndTime,
                    TotalAmount = b.TotalAmount,
                    HostId = b.HostId,
                    CustomerName = walkIn.IsWalkIn && !string.IsNullOrWhiteSpace(walkIn.CustomerName) ? walkIn.CustomerName : b.Host.FullName,
                    CustomerPhone = walkIn.IsWalkIn && !string.IsNullOrWhiteSpace(walkIn.CustomerPhone) ? walkIn.CustomerPhone : b.Host.Phone,
                    CustomerNote = walkIn.Note,
                    ParticipantCount = ticketParticipants.Count,
                    CheckedInCount = ticketParticipants.Count(p => p.IsCheckedIn),
                    LfgCardId = lfg?.Id,
                    LfgAcceptedCount = lfg?.Accepted ?? 0,
                    LfgCheckedInCount = lfg?.CheckedIn ?? 0,
                    CreatedAt = b.CreatedAt
                };
            }).ToList();

            var responseData = new OwnerBookingListResponse
            {
                TotalCount = totalCount,
                Page = page,
                PageSize = pageSize,
                TotalPages = (int)Math.Ceiling((double)totalCount / pageSize),
                TotalActiveRevenue = totalActiveRevenue,
                PendingCount = pendingCount,
                PaidCount = paidCount,
                CheckedInCount = checkedInCount,
                CancelledCount = cancelledCount,
                Items = items
            };

            return new ApiResponse<OwnerBookingListResponse>
            {
                StatusCode = 200,
                Message = totalCount == 0 ? "Không tìm thấy đơn đặt sân nào phù hợp" : "Success",
                Data = responseData
            };
        }

        /// <summary>
        /// Gộp các ca đã khóa liền nhau của cùng 1 sân thành 1 ca dài (ca đầu kéo tới giờ kết thúc ca cuối, giá = tổng, các ca sau xóa mềm).
        /// Ca ở sân khác hoặc không liền nhau vẫn tách riêng. Gọi trong transaction, các ca phải đang được theo dõi (tracked)
        /// </summary>
        /// <summary>Gói định kỳ: từ 4 buổi, giảm Facility.RecurringDiscountPercent mỗi buổi (chủ sân chịu; phí nền tảng 5% tính trên giá đã giảm)</summary>
        internal static int RecurringMinSessions => RuntimeSettings.Int(SettingKeys.BookingRecurringMinSessions);
        internal const string BulkBookingDiscountType = "BULK_BOOKING";
        /// <summary>Gói định kỳ chỉ hủy được cả gói khi còn ít nhất mốc hủy muộn (mặc định 48h) trước buổi đầu tiên; tỷ lệ hoàn theo BookingCancelPolicy tính theo buổi đầu</summary>
        internal static TimeSpan PackageCancelWindow => BookingCancelPolicy.LateRefundBefore;

        /// <summary>
        /// Các buổi (đã gộp ca liền nhau) là 1 gói định kỳ hằng tuần: từ 4 buổi, cùng sân con, cùng thời lượng,
        /// buổi sau bắt đầu đúng 7 ngày sau buổi trước (cùng thứ + giờ, các tuần liên tiếp)
        /// </summary>
        internal static bool IsWeeklyPackage(List<CourtSlot> sessions) => WeeklyPackageError(sessions) == null;

        /// <summary>Lý do các buổi không thành gói định kỳ hằng tuần (null = hợp lệ)</summary>
        internal static string? WeeklyPackageError(List<CourtSlot> sessions)
        {
            if (sessions.Count < RecurringMinSessions)
                return $"Gói định kỳ cần ít nhất {RecurringMinSessions} buổi (các ca liền nhau trong cùng 1 ngày tính là 1 buổi), bạn đang chọn {sessions.Count} buổi.";
            if (sessions.Any(s => s.CourtId != sessions[0].CourtId))
                return "Các buổi của gói định kỳ phải cùng 1 sân con.";
            var ordered = sessions.OrderBy(s => s.StartTime).ToList();
            var length = ordered[0].EndTime - ordered[0].StartTime;
            for (int i = 1; i < ordered.Count; i++)
            {
                if (ordered[i].StartTime - ordered[i - 1].StartTime != TimeSpan.FromDays(7))
                    return $"Buổi {VietnamTime.Format(ordered[i].StartTime)} không cách đúng 1 tuần (cùng thứ, cùng giờ) so với buổi {VietnamTime.Format(ordered[i - 1].StartTime)}. Gói định kỳ phải là các tuần liên tiếp, mỗi tuần 1 buổi.";
                if (ordered[i].EndTime - ordered[i].StartTime != length)
                    return $"Buổi {VietnamTime.Format(ordered[i].StartTime)} dài {(ordered[i].EndTime - ordered[i].StartTime).TotalMinutes:0} phút, khác buổi đầu ({length.TotalMinutes:0} phút). Các buổi của gói định kỳ phải dài bằng nhau.";
            }
            return null;
        }

        internal static List<CourtSlot> MergeConsecutiveSlots(List<CourtSlot> slots)
        {
            var heads = new List<CourtSlot>();
            foreach (var slot in slots.OrderBy(s => s.CourtId).ThenBy(s => s.StartTime))
            {
                var last = heads.Count == 0 ? null : heads[^1];
                if (last != null && last.CourtId == slot.CourtId && last.EndTime == slot.StartTime)
                {
                    last.EndTime = slot.EndTime;
                    last.Price += slot.Price;
                    // Đánh dấu ca con để hủy đơn thì tách lại được (BookingSlotRelease)
                    BookingSlotRelease.MarkMergedPiece(slot);
                }
                else heads.Add(slot);
            }
            return heads.OrderBy(s => s.StartTime).ToList();
        }

        public async Task<ApiResponse<object?>> CreateWalkInBookingAsync(Guid ownerId, CreateWalkInBookingRequest request)
        {
            if (request == null)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Dữ liệu đặt sân vãng lai không hợp lệ", Data = null };
            }

            var (sortedSlotIdsToLock, resolveError) = await ResolveTargetSlotIdsAsync(
                request.CourtSlotId,
                request.CourtSlotIds,
                request.NumberOfSlots);

            if (resolveError != null)
            {
                return resolveError;
            }

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var lockedSlots = new List<CourtSlot>();
                var slotFacilities = new Dictionary<Guid, Facility>();

                foreach (var slotId in sortedSlotIdsToLock!)
                {
                    var slot = await _slotRepo.GetSlotForUpdateAsync(slotId);
                    if (slot == null)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 404, Message = $"Không tìm thấy ca sân ({slotId})", Data = null };
                    }

                    var court = await _context.Courts
                        .Include(c => c.Facility)
                        .FirstOrDefaultAsync(c => c.Id == slot.CourtId);

                    if (court?.Facility == null || court.Facility.OwnerId != ownerId)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?>
                        {
                            StatusCode = 403,
                            Message = "Bạn chỉ có quyền tạo đơn đặt sân vãng lai (Walk-in) trên các sân thuộc cơ sở của mình",
                            Data = null
                        };
                    }

                    if (!IsFreeFor(slot, ownerId, DateTimeOffset.UtcNow))
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = $"Ca sân ({VietnamTime.Format(slot.StartTime, "HH:mm")} - {VietnamTime.Format(slot.EndTime, "HH:mm")} ngày {VietnamTime.Format(slot.StartTime, "dd/MM/yyyy")}) đã có người đặt hoặc đang bảo trì",
                            Data = null
                        };
                    }

                    // Tại quầy vẫn nhận ca đang diễn ra (khách tới chơi ngay), nhưng không nhận ca đã kết thúc
                    if (slot.EndTime <= DateTimeOffset.UtcNow)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = $"Ca sân ({VietnamTime.Format(slot.StartTime, "HH:mm")} - {VietnamTime.Format(slot.EndTime, "HH:mm")} ngày {VietnamTime.Format(slot.StartTime, "dd/MM/yyyy")}) đã kết thúc, không thể tạo đơn",
                            Data = null
                        };
                    }

                    if (!await IsCourtBookableAsync(slot.CourtId))
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 400, Message = CourtNotBookableMessage, Data = null };
                    }

                    if (court.Facility.IsSuspended)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 400, Message = WalkInSuspendedMessage, Data = null };
                    }

                    lockedSlots.Add(slot);
                    slotFacilities[slot.Id] = court.Facility;
                }

                lockedSlots = lockedSlots.OrderBy(s => s.StartTime).ToList();
                // Các ca liền nhau cùng sân gộp thành 1 ca dài -> 1 đơn, 1 mã QR (VD 8 ca 15 phút 11:30 - 13:30)
                int pickedSlots = lockedSlots.Count;
                lockedSlots = MergeConsecutiveSlots(lockedSlots);

                // Tìm tài khoản khách hàng (nếu có truyền CustomerAccountId hoặc tìm theo SĐT)
                SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities.Account? customerAccount = null;
                if (request.CustomerAccountId.HasValue && request.CustomerAccountId.Value != Guid.Empty)
                {
                    customerAccount = await _context.Accounts
                        .AsNoTracking()
                        .FirstOrDefaultAsync(a => a.Id == request.CustomerAccountId.Value && a.IsActive);

                    if (customerAccount == null)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy tài khoản khách hàng được chỉ định", Data = null };
                    }
                }
                else if (!string.IsNullOrWhiteSpace(request.CustomerPhone))
                {
                    string phoneTrimmed = request.CustomerPhone.Trim();
                    customerAccount = await _context.Accounts
                        .AsNoTracking()
                        .FirstOrDefaultAsync(a => a.Phone == phoneTrimmed && a.IsActive);
                }

                // Nếu khách chưa có tài khoản trên App, gắn HostId = ownerId (đại diện quầy lễ tân)
                Guid effectiveHostId = customerAccount?.Id ?? ownerId;
                string safeName = (!string.IsNullOrWhiteSpace(request.CustomerName)
                    ? request.CustomerName.Trim()
                    : (customerAccount?.FullName ?? "Khách vãng lai")).Replace("|", "-");
                string safePhone = (!string.IsNullOrWhiteSpace(request.CustomerPhone)
                    ? request.CustomerPhone.Trim()
                    : (customerAccount?.Phone ?? "")).Replace("|", "-");
                string safeNote = (request.Note?.Trim() ?? "Đặt trực tiếp tại quầy (Walk-in)").Replace("|", "-");

                string walkInMarker = $"WALKIN|{safeName}|{safePhone}|{safeNote}";
                decimal grandTotalAmount = lockedSlots.Sum(s => s.Price);
                // Check-in ngay chỉ áp dụng ca đang trong khung check-in (từ X phút trước giờ chơi tới hết ca); ca sau đó check-in khi khách tới
                var checkInOpenBefore = TimeSpan.FromMinutes(await PlatformSettings.GetCheckInOpenBeforeMinutesAsync(_context));
                var walkInNow = DateTimeOffset.UtcNow;
                bool CanAutoCheckIn(CourtSlot s) => request.AutoCheckIn && walkInNow >= s.StartTime - checkInOpenBefore && walkInNow <= s.EndTime;
                int autoCheckedInSlots = 0;

                var createdBookings = new List<Booking>();

                foreach (var slot in lockedSlots)
                {
                    slot.Status = CourtSlotStatus.Booked;
                    slot.HeldByUserId = null;
                    slot.HeldUntil = null;
                    _context.CourtSlots.Update(slot);
                    bool checkInNow = CanAutoCheckIn(slot);
                    if (checkInNow) autoCheckedInSlots++;

                    var booking = new Booking
                    {
                        Id = Guid.NewGuid(),
                        HostId = effectiveHostId,
                        CourtSlotId = slot.Id,
                        TotalAmount = slot.Price,
                        OriginalAmount = slot.Price,
                        DynamicQRCode = walkInMarker,
                        Status = checkInNow ? BookingStatus.CHECKED_IN : BookingStatus.PAID,
                        CreatedAt = DateTimeOffset.UtcNow
                    };
                    _context.Bookings.Add(booking);
                    createdBookings.Add(booking);

                    var participant = new BookingParticipant
                    {
                        Id = Guid.NewGuid(),
                        BookingId = booking.Id,
                        UserId = effectiveHostId,
                        AmountContributed = slot.Price,
                        PaymentStatus = PaymentStatus.PAID,
                        QrCode = QrTokens.New(QrTokens.BookingPrefix),
                        IsCheckedIn = checkInNow
                    };
                    _context.BookingParticipants.Add(participant);

                    if (checkInNow)
                    {
                        _context.CheckInLogs.Add(new CheckInLog
                        {
                            Id = Guid.NewGuid(),
                            FacilityId = slotFacilities[slot.Id].Id,
                            BookingParticipantId = participant.Id,
                            ScannedById = ownerId
                        });
                    }
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return new ApiResponse<object?>
                {
                    StatusCode = 201,
                    Message = $"Tạo đơn đặt sân vãng lai (Walk-in) thành công cho {lockedSlots.Count} ca sân! Tổng tiền tại quầy: {grandTotalAmount:N0} Điểm."
                        + (!request.AutoCheckIn ? ""
                            : autoCheckedInSlots == lockedSlots.Count ? " Đã check-in khách."
                            : $" Đã check-in {autoCheckedInSlots}/{lockedSlots.Count} ca; các ca chưa tới giờ check-in khi khách tới (mở từ {checkInOpenBefore.TotalMinutes:0} phút trước giờ chơi)."),
                    Data = new
                    {
                        id = createdBookings.First().Id,
                        bookingIds = createdBookings.Select(b => b.Id).ToList(),
                        isWalkIn = true,
                        linkedCustomerAccountId = customerAccount?.Id,
                        customerName = safeName,
                        customerPhone = safePhone,
                        note = safeNote,
                        autoCheckedIn = autoCheckedInSlots > 0,
                        autoCheckedInSlots,
                        totalSlots = lockedSlots.Count,
                        pickedSlots,
                        totalAmount = grandTotalAmount,
                        bookings = createdBookings.Select((b, idx) => new
                        {
                            bookingId = b.Id,
                            courtSlotId = lockedSlots[idx].Id,
                            courtId = lockedSlots[idx].CourtId,
                            startTime = lockedSlots[idx].StartTime,
                            endTime = lockedSlots[idx].EndTime,
                            slotPrice = lockedSlots[idx].Price,
                            status = b.Status.ToString()
                        }).ToList()
                    }
                };
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "CreateWalkInBookingAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau.", Data = null };
            }
        }

        /// <summary>
        /// Chủ sân / Admin hủy booking đang gắn với kèo LFG: hủy kèo và hoàn 100% tiền người tham gia (dùng chung transaction).
        /// Gọi SAU khi đã hoàn tiền sân cho chủ kèo.
        /// </summary>
        private async Task<LfgCancellationHelper.Result?> CancelLinkedLfgAsync(Guid bookingId, string reason)
        {
            // Khóa dòng kèo để không chạy song song với check-in / job chuyển tiền tạm giữ cho chủ kèo
            var card = await _context.LfgCards
                .FromSqlInterpolated($"SELECT * FROM \"LfgCards\" WHERE \"BookingId\" = {bookingId} AND NOT \"IsDeleted\" AND \"Status\" <> 'CANCELLED' FOR UPDATE")
                .FirstOrDefaultAsync();
            return card == null ? null : await LfgCancellationHelper.CancelAsync(_context, _walletRepo, _logger, card, reason, bookingRefunded: true);
        }

        public async Task<ApiResponse<object?>> OwnerCancelBookingAsync(Guid ownerId, Guid bookingId, OwnerCancelBookingRequest? request)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await LockBookingsAsync(bookingId);
                var booking = await _context.Bookings
                    .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                    .Include(b => b.Participants)
                    .FirstOrDefaultAsync(b => b.Id == bookingId);

                if (booking == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

                if (booking.CourtSlot?.Court?.Facility == null || booking.CourtSlot.Court.Facility.OwnerId != ownerId)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền hủy đơn đặt sân của cơ sở khác", Data = null };

                if (booking.Status == BookingStatus.CANCELLED)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân này đã được hủy trước đó", Data = null };

                var (finalReason, justifiedReason, reasonError) = ResolveOwnerCancellationReason(request);
                if (reasonError != null)
                    return new ApiResponse<object?> { StatusCode = 400, Message = reasonError, Data = null };
                bool isWalkIn = ParseWalkInMetadata(booking.DynamicQRCode).IsWalkIn;

                // Đơn qua app đã tới giờ chơi / đã check-in / đã chốt tiền: chủ sân không hủy được nữa, hoàn tiền phải qua khiếu nại -> Admin.
                // Đơn tại quầy chỉ chặn khi ca đã kết thúc (không có tiền qua ví)
                var nowUtc = DateTimeOffset.UtcNow;
                if (isWalkIn ? booking.CourtSlot.EndTime <= nowUtc
                        : booking.CourtSlot.StartTime <= nowUtc || booking.Status == BookingStatus.CHECKED_IN || booking.SettledAt != null)
                    return new ApiResponse<object?> { StatusCode = 400, Message = OwnerCancelStartedMessage, Data = null };

                // Chủ sân chủ động hủy (do sự cố sân, mưa bão, bảo trì...) -> Luôn hoàn tiền 100% cho khách đặt qua App bất kể trước hay dưới 24h
                decimal refundAmount = isWalkIn ? 0m : booking.TotalAmount;
                decimal penaltyAmount = 0m;
                string refundStatus = isWalkIn ? "WALKIN_OFFLINE_REFUND" : "REFUNDED_BY_OWNER";

                // Người đã trả tiền cho đơn (lấy trước khi hoàn vì hoàn sẽ đổi trạng thái): người đặt và người góp tiền chia tiền
                var payerIds = new HashSet<Guid>();
                if (!isWalkIn)
                {
                    if (booking.PaidAmount > 0) payerIds.Add(booking.HostId);
                    foreach (var p in booking.Participants.Where(p => !p.IsDeleted && p.AmountContributed > 0
                                 && p.PaymentStatus is PaymentStatus.HELD or PaymentStatus.PAID or PaymentStatus.CHECKED_IN or PaymentStatus.RELEASED))
                        payerIds.Add(p.UserId);
                }

                var cancelLog = new BookingCancellation
                {
                    Id = Guid.NewGuid(),
                    BookingId = booking.Id,
                    CancelledBy = ownerId,
                    Reason = finalReason,
                    RefundAmount = refundAmount,
                    PenaltyAmount = penaltyAmount
                };
                _context.Set<BookingCancellation>().Add(cancelLog);

                bool hadVoucher = booking.VoucherId != null;
                if (!isWalkIn)
                {
                    refundAmount = await BookingPayoutHelper.RefundAsync(_context, _walletRepo, _configuration, booking, refundAmount, refundStatus, refundPercent: 100m);
                    cancelLog.RefundAmount = refundAmount;
                }
                bool voucherReturned = hadVoucher && booking.VoucherId == null;

                booking.Status = BookingStatus.CANCELLED;
                bool lockSlot = request?.LockSlotAfterCancel == true;
                await BookingSlotRelease.ReleaseAsync(_context, booking, lockSlot ? CourtSlotStatus.Maintenance : CourtSlotStatus.Available);

                // Booking của kèo LFG: hủy kèo và hoàn tiền cho người tham gia (sau khi đã hoàn tiền sân cho chủ kèo)
                var lfg = await CancelLinkedLfgAsync(booking.Id, $"Chủ sân hủy đặt sân: {finalReason}");

                // Phạt chủ sân hủy đơn của khách: +1 lần hủy (câu lệnh cập nhật trực tiếp để không mất lượt khi hủy đồng thời),
                // trừ % giá trị đơn từ ví chủ sân vào doanh thu hệ thống (ví có thể âm); dưới 48 giờ trước giờ chơi phạt 20%.
                // Trừ Fair Play: lý do chính đáng -10 khi dưới 48 giờ; lý do không chính đáng -20 khi dưới 48 giờ, -10 khi từ 48 giờ.
                // Đền bù mỗi người đã trả tiền (kể cả người tham gia kèo LFG của đơn) 1 mã giảm giá, hệ thống chi từ tiền phạt
                var voucherUserIds = new List<Guid>();
                bool lateCancel = booking.CourtSlot.StartTime - DateTimeOffset.UtcNow < OwnerLateCancelWindow;
                decimal ownerFine = 0m, ownerFairPlay = 0m;
                if (!isWalkIn)
                {
                    await _context.Accounts.Where(a => a.Id == ownerId)
                        .ExecuteUpdateAsync(s => s.SetProperty(a => a.OwnerCancelCount, a => a.OwnerCancelCount + 1));

                    ownerFine = Math.Round(booking.TotalAmount * (lateCancel ? OwnerLateCancelFinePercent : OwnerCancelFinePercent) / 100m, 0);
                    if (ownerFine > 0)
                    {
                        var ownerWallet = await _walletRepo.GetOrCreateWalletForUpdateAsync(ownerId);
                        ownerWallet.Balance -= ownerFine;
                        _context.Transactions.Add(new Transaction
                        {
                            Id = Guid.NewGuid(), WalletId = ownerWallet.Id, Type = TransactionType.PAYOUT, Amount = ownerFine,
                            Status = WalletTransactionDisplay.OwnerCancelPenaltyStatus, ReferenceId = booking.Id
                        });
                    }
                    decimal fairPlayDelta = justifiedReason
                        ? (lateCancel ? FairPlayRules.OwnerLateCancelPenalty : 0m)
                        : (lateCancel ? FairPlayRules.OwnerUnjustifiedLateCancelPenalty : FairPlayRules.OwnerUnjustifiedCancelPenalty);
                    if (fairPlayDelta != 0)
                        ownerFairPlay = await FairPlayRules.ApplyAsync(_context, ownerId, fairPlayDelta, FairPlayRules.SourceCancel,
                            $"Chủ sân hủy đơn của khách {(lateCancel ? "dưới" : "từ")} {OwnerLateCancelWindow.TotalHours:0} giờ trước giờ chơi{(justifiedReason ? "" : " với lý do không chính đáng")}: {finalReason}", booking.Id);

                    if (lfg != null)
                    {
                        foreach (var (userId, amount) in lfg.Participants)
                        {
                            if (amount > 0)
                                payerIds.Add(userId);
                        }
                    }

                    voucherUserIds = await _voucherService.IssueOwnerCancellationVouchersAsync(
                        booking.Id,
                        payerIds);
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                if (lfg != null) await LfgCancellationHelper.NotifyAsync(_notificationService, _logger, lfg, "Chủ sân", finalReason, bookingCancelled: true);
                if (!isWalkIn)
                    await NotifyBookingAsync(booking.HostId, "Đơn đặt sân bị chủ sân hủy",
                        $"Chủ sân đã hủy đơn tại {booking.CourtSlot.Court.Facility.Name} - {booking.CourtSlot.Court.Name} ({PlayTime(booking.CourtSlot.StartTime)}). Lý do: {finalReason}. Bạn được hoàn 100% ({refundAmount:N0} Điểm) vào ví."
                        + (voucherReturned ? " Voucher đã dùng cho đơn được trả lại vào ví voucher của bạn." : ""), booking.Id);
                // Thông báo realtime (SignalR + push) cho từng người được đền bù
                int voucherPercent = voucherUserIds.Count > 0 ? await VoucherService.GetOwnerCancelVoucherPercentAsync(_context) : 0;
                foreach (var userId in voucherUserIds)
                    await NotifyBookingAsync(
                        userId,
                        "Nhận mã giảm giá đền bù",
                        VoucherService.OwnerCancelVoucherMessage(voucherPercent),
                        booking.Id);

                string slotStateMsg = lockSlot ? "Ca sân đã chuyển sang trạng thái Bảo trì (Maintenance)." : "Ca sân đã được mở lại (Available).";
                string lfgMsg = lfg == null ? "" : lfg.RefundedCount > 0 ? $" Kèo LFG của đơn đã bị hủy, hoàn {lfg.TotalRefunded:N0} Điểm cho {lfg.RefundedCount} người tham gia." : " Kèo LFG của đơn đã bị hủy.";
                string message = (isWalkIn
                    ? $"Đã hủy đơn khách vãng lai tại quầy. {slotStateMsg}"
                    : $"Chủ sân hủy đơn thành công. Đã hoàn 100% ({refundAmount:N0} Điểm) về ví của khách hàng. {slotStateMsg}") + lfgMsg
                    + (voucherUserIds.Count > 0 ? $" Hệ thống đã cấp mã giảm {voucherPercent}% cho {voucherUserIds.Count} khách để đền bù." : "")
                    + (ownerFine > 0 ? $" Bạn bị phạt {ownerFine:N0} Điểm ({(lateCancel ? OwnerLateCancelFinePercent : OwnerCancelFinePercent):0.##}% giá trị đơn{(lateCancel ? $", hủy dưới {OwnerLateCancelWindow.TotalHours:0} giờ trước giờ chơi" : "")}) trừ vào ví." : "")
                    + (ownerFairPlay != 0 ? $" Bạn bị trừ {Math.Abs(ownerFairPlay):0.##} điểm uy tín (Fair Play){(justifiedReason ? "" : " do lý do hủy không chính đáng")}." : "");

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = message,
                    Data = new
                    {
                        bookingId = booking.Id,
                        status = booking.Status.ToString(),
                        slotStatus = booking.CourtSlot.Status.ToString(),
                        isWalkIn,
                        reason = finalReason,
                        cancelReasonId = request!.CancelReasonId,
                        isJustifiedReason = justifiedReason,
                        refundStatus,
                        refundAmount,
                        penaltyAmount,
                        lfgRefundedParticipants = lfg?.RefundedCount ?? 0,
                        lfgTotalRefunded = lfg?.TotalRefunded ?? 0m,
                        vouchersIssued = voucherUserIds.Count,
                        voucherReturned,
                        lateCancel,
                        ownerPenaltyAmount = ownerFine,
                        ownerFairPlayPenalty = ownerFairPlay
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "OwnerCancelBookingAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau.", Data = null };
            }
        }

        public async Task<ApiResponse<object?>> OwnerManualCheckInAsync(Guid ownerId, Guid bookingId, OwnerManualCheckInRequest? request)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Người chơi kèo LFG của đơn (không có vé đơn): điểm danh theo vé kèo, khóa kèo rồi đơn như khi quét QR vé kèo
                if (request?.ParticipantUserId is Guid targetUserId && targetUserId != Guid.Empty)
                {
                    var lfgParticipant = await FindLfgPlayerOfBookingAsync(bookingId, targetUserId);
                    if (lfgParticipant != null)
                        return await OwnerManualCheckInLfgAsync(ownerId, lfgParticipant, tx);
                }

                // Khóa đơn (cùng thứ tự với quét QR / kết thúc ca): hai thao tác cùng lúc không tạo 2 lượt check-in
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE");
                var booking = await _context.Bookings
                    .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                    .Include(b => b.Participants)
                    .FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted);

                if (booking == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

                if (booking.CourtSlot?.Court?.Facility == null || booking.CourtSlot.Court.Facility.OwnerId != ownerId)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền điểm danh đơn đặt sân của cơ sở khác", Data = null };

                if (booking.Status == BookingStatus.CANCELLED)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân đã bị hủy, không thể điểm danh", Data = null };

                if (booking.Status == BookingStatus.PENDING)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn chia tiền chưa góp đủ, chưa thể check-in", Data = null };

                // Cùng khung giờ với quét QR: từ X phút trước giờ chơi (cài đặt) tới khi hết ca
                var timeError = await CheckInService.CheckTimeWindowAsync(_context, booking.CourtSlot.StartTime, booking.CourtSlot.EndTime);
                if (timeError != null)
                    return new ApiResponse<object?> { StatusCode = 400, Message = timeError, Data = null };
                if (await CheckInService.IsSessionEndedAsync(_context, booking.Id))
                    return new ApiResponse<object?> { StatusCode = 400, Message = CheckInService.SessionEndedMessage, Data = null };

                Guid facilityId = booking.CourtSlot.Court.FacilityId;
                var targetParticipants = new List<BookingParticipant>();
                // Người đã bị bỏ khỏi đơn (người tạo đơn trả thay) / đã hoàn tiền không được điểm danh.
                // Dòng góp tiền không vé của người chơi kèo LFG cũng bỏ qua: họ check-in bằng vé kèo
                var lfgShareUserIds = (await _context.LfgParticipants.AsNoTracking()
                    .Where(p => p.LfgCard.BookingId == booking.Id && !p.IsDeleted && p.UserId != null && p.UserId != booking.HostId)
                    .Select(p => p.UserId!.Value).ToListAsync()).ToHashSet();
                var activeParticipants = booking.Participants
                    .Where(x => !x.IsDeleted && x.PaymentStatus != PaymentStatus.REFUNDED
                        && !(string.IsNullOrEmpty(x.QrCode) && lfgShareUserIds.Contains(x.UserId)))
                    .ToList();

                if (request?.ParticipantUserId.HasValue == true && request.ParticipantUserId.Value != Guid.Empty)
                {
                    var p = activeParticipants.FirstOrDefault(x => x.UserId == request.ParticipantUserId.Value);
                    if (p == null)
                        return new ApiResponse<object?> { StatusCode = 404, Message = "Người chơi này không nằm trong danh sách tham gia đơn đặt sân", Data = null };
                    targetParticipants.Add(p);
                }
                else if (request == null || request.CheckInAllParticipants)
                {
                    targetParticipants.AddRange(activeParticipants);
                }
                else
                {
                    var hostPart = activeParticipants.FirstOrDefault(x => x.UserId == booking.HostId);
                    if (hostPart != null) targetParticipants.Add(hostPart);
                }

                int newlyCheckedIn = 0;
                string lateNote = "";
                var checkedInUserIds = new List<Guid>();
                foreach (var part in targetParticipants)
                {
                    if (!part.IsCheckedIn)
                    {
                        checkedInUserIds.Add(part.UserId);
                        part.IsCheckedIn = true;
                        _context.BookingParticipants.Update(part);
                        _context.CheckInLogs.Add(new CheckInLog
                        {
                            Id = Guid.NewGuid(),
                            FacilityId = facilityId,
                            BookingParticipantId = part.Id,
                            ScannedById = ownerId
                        });
                        // Cùng luật với quét QR: chủ kèo LFG của đơn check-in trễ quá 15 phút bị trừ Fair Play
                        lateNote += await CheckInService.PenalizeLfgHostLateAsync(_context, booking.Id, part.UserId, booking.CourtSlot.StartTime);
                        newlyCheckedIn++;
                    }
                }

                if (booking.Status == BookingStatus.PAID)
                {
                    booking.Status = BookingStatus.CHECKED_IN;
                    _context.Bookings.Update(booking);
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                // Đơn tại quầy của khách không có tài khoản gắn vào chủ sân: không tự báo cho chính mình
                foreach (var userId in checkedInUserIds.Where(id => id != ownerId).Distinct())
                    await CheckInService.NotifyCheckedInAsync(_notificationService, _logger, userId, NotificationTypes.Booking, NotificationReferenceTypes.Booking, booking.Id);

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = (newlyCheckedIn > 0
                        ? $"Điểm danh thủ công thành công cho {newlyCheckedIn} người chơi!"
                        : "Tất cả người chơi được chọn đã được điểm danh trước đó.") + lateNote,
                    Data = new
                    {
                        bookingId = booking.Id,
                        bookingStatus = booking.Status.ToString(),
                        newlyCheckedInCount = newlyCheckedIn,
                        totalCheckedInCount = activeParticipants.Count(p => p.IsCheckedIn),
                        totalParticipants = activeParticipants.Count
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "OwnerManualCheckInAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau.", Data = null };
            }
        }

        /// <summary>
        /// Người chơi kèo LFG (không phải chủ kèo) trên đơn sân, chưa có vé đơn: điểm danh tay họ theo vé kèo.
        /// Ưu tiên lượt đang ACCEPTED (người chơi từng rời rồi vào lại có nhiều dòng)
        /// </summary>
        private async Task<LfgParticipant?> FindLfgPlayerOfBookingAsync(Guid bookingId, Guid userId)
        {
            bool hasBookingTicket = await _context.BookingParticipants.AnyAsync(p => p.BookingId == bookingId && p.UserId == userId && !p.IsDeleted && p.QrCode != null && p.QrCode != "");
            if (hasBookingTicket) return null;
            return await _context.LfgParticipants
                .Include(x => x.LfgCard).ThenInclude(c => c.Booking).ThenInclude(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                .Where(x => x.LfgCard.BookingId == bookingId && !x.LfgCard.IsDeleted && x.UserId == userId && x.UserId != x.LfgCard.HostId && !x.IsDeleted)
                .OrderByDescending(x => x.Status == LfgParticipantStatus.ACCEPTED).ThenByDescending(x => x.JoinedAt)
                .FirstOrDefaultAsync();
        }

        /// <summary>Điểm danh tay 1 người chơi kèo LFG: cùng điều kiện và hệ quả với quét QR vé kèo (chuyển tiền tạm giữ, phạt trễ)</summary>
        private async Task<ApiResponse<object?>> OwnerManualCheckInLfgAsync(Guid ownerId, LfgParticipant lp, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx)
        {
            var booking = lp.LfgCard.Booking;
            if (booking.CourtSlot.Court.Facility.OwnerId != ownerId)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền điểm danh đơn đặt sân của cơ sở khác", Data = null };
            if (booking.Status == BookingStatus.CANCELLED)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân đã bị hủy, không thể điểm danh", Data = null };

            var (error, note) = await CheckInService.CheckInLfgParticipantAsync(_context, _walletRepo, _logger, lp, booking.CourtSlot.Court.FacilityId, ownerId);
            bool alreadyCheckedIn = error != null && lp.IsCheckedIn;
            if (error != null && !alreadyCheckedIn)
                return new ApiResponse<object?> { StatusCode = 400, Message = error, Data = null };

            if (!alreadyCheckedIn)
            {
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                await CheckInService.NotifyCheckedInAsync(_notificationService, _logger, lp.UserId, NotificationTypes.Lfg, NotificationReferenceTypes.LfgCard, lp.LfgCardId);
            }

            var lfgCounts = await _context.LfgParticipants.AsNoTracking()
                .Where(p => p.LfgCardId == lp.LfgCardId && !p.IsDeleted && p.Status == LfgParticipantStatus.ACCEPTED)
                .GroupBy(_ => 1).Select(g => new { Total = g.Count(), CheckedIn = g.Count(p => p.IsCheckedIn) }).FirstOrDefaultAsync();
            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = alreadyCheckedIn ? "Người chơi kèo này đã được điểm danh trước đó." : "Điểm danh thủ công thành công cho 1 người chơi kèo LFG!" + note,
                Data = new
                {
                    bookingId = booking.Id,
                    bookingStatus = booking.Status.ToString(),
                    ticketType = "LFG",
                    lfgCardId = lp.LfgCardId,
                    newlyCheckedInCount = alreadyCheckedIn ? 0 : 1,
                    totalCheckedInCount = lfgCounts?.CheckedIn ?? 0,
                    totalParticipants = lfgCounts?.Total ?? 0
                }
            };
        }

        /// <summary>
        /// Chủ sân kết thúc ca sớm (khách về sớm): check-out mọi lượt check-in còn mở của đơn, gồm cả vé kèo LFG gắn với đơn.
        /// Không hoàn tiền, không đổi trạng thái đơn / ca sân; sau đó không check-in thêm được vào ca này
        /// </summary>
        public async Task<ApiResponse<object?>> OwnerEndSessionAsync(Guid ownerId, Guid bookingId)
        {
            var booking = await _context.Bookings.AsNoTracking()
                .Where(b => b.Id == bookingId && !b.IsDeleted)
                .Select(b => new { b.Id, b.Status, b.CourtSlot.StartTime, b.CourtSlot.EndTime, OwnerId = b.CourtSlot.Court.Facility.OwnerId })
                .FirstOrDefaultAsync();
            if (booking == null)
                return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };
            if (booking.OwnerId != ownerId)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không có quyền kết thúc ca của cơ sở khác", Data = null };
            if (booking.Status == BookingStatus.CANCELLED)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân đã bị hủy", Data = null };

            var now = DateTimeOffset.UtcNow;
            if (now < booking.StartTime)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Ca chơi chưa bắt đầu, chưa thể kết thúc", Data = null };
            if (now >= booking.EndTime)
                return new ApiResponse<object?> { StatusCode = 400, Message = "Ca chơi đã hết giờ, hệ thống sẽ tự check-out", Data = null };

            List<Guid> playerIds;
            int checkedOutCount;
            using (var tx = await _context.Database.BeginTransactionAsync())
            {
                // Khóa đơn: không xen giữa lúc đang quét QR / điểm danh thủ công cùng đơn
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE");
                var openLogs = await _context.CheckInLogs
                    .Include(c => c.BookingParticipant)
                    .Include(c => c.LfgParticipant)
                    .Where(c => !c.IsDeleted && c.CheckedOutAt == null
                        && ((c.BookingParticipantId != null && c.BookingParticipant!.BookingId == bookingId)
                            || (c.LfgParticipantId != null && c.LfgParticipant!.LfgCard.BookingId == bookingId)))
                    .ToListAsync();
                if (openLogs.Count == 0)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Chưa có người chơi nào đang check-in trong ca này", Data = null };

                foreach (var log in openLogs)
                {
                    log.CheckedOutAt = now;
                    log.CheckOutType = CheckOutType.OWNER;
                }
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                checkedOutCount = openLogs.Count;
                playerIds = openLogs.Select(l => l.BookingParticipant?.UserId ?? l.LfgParticipant?.UserId)
                    .Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
            }

            foreach (var playerId in playerIds)
                await NotifyBookingAsync(playerId, "Ca chơi đã kết thúc",
                    $"Chủ sân đã kết thúc ca chơi lúc {VietnamTime.ToVietnam(now):HH:mm}. Bạn đã được check-out.", bookingId);

            return new ApiResponse<object?>
            {
                StatusCode = 200,
                Message = $"Đã kết thúc ca chơi, check-out {checkedOutCount} người chơi.",
                Data = new { bookingId, checkedOutCount, checkedOutAt = VietnamTime.ToVietnam(now) }
            };
        }

        // =========================================================================
        // PHẦN 3: ROLE ADMIN (QUẢN LÝ TOÀN SÀN, THỐNG KÊ & XỬ LÝ KHIẾU NẠI)
        // =========================================================================

        public async Task<ApiResponse<AdminBookingListResponse>> GetAdminBookingsAsync(AdminBookingFilterRequest filter)
        {
            filter ??= new AdminBookingFilterRequest();
            int page = filter.Page <= 0 ? 1 : filter.Page;
            int pageSize = filter.PageSize <= 0 ? 20 : Math.Min(filter.PageSize, 100);
            if (!filter.Date.HasValue && filter.DateFrom.HasValue && filter.DateTo.HasValue && filter.DateFrom.Value.Date > filter.DateTo.Value.Date)
                return new ApiResponse<AdminBookingListResponse> { StatusCode = 400, Message = "Ngày bắt đầu không được lớn hơn ngày kết thúc", Data = null };

            var query = _context.Bookings
                .AsNoTracking()
                .AsQueryable();

            if (filter.FacilityId.HasValue)
            {
                query = query.Where(b => b.CourtSlot.Court.FacilityId == filter.FacilityId.Value);
            }

            if (filter.OwnerId.HasValue)
            {
                query = query.Where(b => b.CourtSlot.Court.Facility.OwnerId == filter.OwnerId.Value);
            }

            if (filter.CourtId.HasValue)
            {
                query = query.Where(b => b.CourtSlot.CourtId == filter.CourtId.Value);
            }

            if (filter.HostId.HasValue)
            {
                query = query.Where(b => b.HostId == filter.HostId.Value);
            }

            if (filter.IsWalkIn.HasValue)
            {
                if (filter.IsWalkIn.Value)
                {
                    query = query.Where(b => b.DynamicQRCode != null && b.DynamicQRCode.StartsWith("WALKIN|"));
                }
                else
                {
                    query = query.Where(b => b.DynamicQRCode == null || !b.DynamicQRCode.StartsWith("WALKIN|"));
                }
            }

            if (filter.Date.HasValue)
            {
                var startDay = VietnamTime.StartOfDayUtc(filter.Date.Value);
                var endDay = startDay.AddDays(1);
                query = query.Where(b => b.CourtSlot.StartTime >= startDay && b.CourtSlot.StartTime < endDay);
            }
            else
            {
                if (filter.DateFrom.HasValue)
                {
                    var fromUtc = VietnamTime.StartOfDayUtc(filter.DateFrom.Value);
                    query = query.Where(b => b.CourtSlot.StartTime >= fromUtc);
                }
                if (filter.DateTo.HasValue)
                {
                    var toUtc = VietnamTime.StartOfDayUtc(filter.DateTo.Value.Date.AddDays(1));
                    query = query.Where(b => b.CourtSlot.StartTime < toUtc);
                }
            }

            BookingStatus? statusFilter = null;
            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                if (!Enum.TryParse<BookingStatus>(filter.Status.Trim(), true, out var parsedStatus))
                    return new ApiResponse<AdminBookingListResponse> { StatusCode = 400, Message = "Trạng thái lọc không hợp lệ (PENDING, PAID, CHECKED_IN, CANCELLED)", Data = null };
                statusFilter = parsedStatus;
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                string kw = filter.Search.Trim().ToLower();
                query = query.Where(b =>
                    b.Host.FullName.ToLower().Contains(kw) ||
                    (b.Host.Phone != null && b.Host.Phone.ToLower().Contains(kw)) ||
                    b.CourtSlot.Court.Facility.Name.ToLower().Contains(kw) ||
                    b.CourtSlot.Court.Facility.Owner.FullName.ToLower().Contains(kw) ||
                    (b.DynamicQRCode != null && b.DynamicQRCode.ToLower().Contains(kw)) ||
                    b.Id.ToString().ToLower().Contains(kw));
            }

            // Ô đếm theo trạng thái + doanh thu: theo mọi bộ lọc trừ status (số trên tab không đổi khi chuyển tab)
            var (statsTotal, totalActiveRevenue, paidCount, checkedInCount, cancelledCount) = await CountByStatusAsync(query);
            int pendingCount = statsTotal - paidCount - checkedInCount - cancelledCount;
            if (statusFilter.HasValue)
                query = query.Where(b => b.Status == statusFilter.Value);
            int totalCount = statusFilter.HasValue ? await query.CountAsync() : statsTotal;

            var pagedBookings = await query
                .Include(b => b.Host)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility).ThenInclude(f => f.Owner)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Category)
                .Include(b => b.Participants.Where(p => !p.IsDeleted))
                .OrderByDescending(b => b.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .AsSplitQuery()
                .ToListAsync();

            // 1 đơn có thể có nhiều dòng hủy (vd kèo LFG + đơn sân): lấy dòng mới nhất
            var pagedBookingIds = pagedBookings.Select(b => b.Id).ToList();
            var cancellationsMap = (await _context.BookingCancellations
                    .AsNoTracking()
                    .Where(c => pagedBookingIds.Contains(c.BookingId))
                    .ToListAsync())
                .GroupBy(c => c.BookingId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.CreatedAt).First());

            // Người chơi kèo LFG không tính vào số người của đơn (họ có vé kèo riêng): đếm riêng theo kèo
            var lfgShareUserIds = await LfgShareUserIdsAsync(pagedBookingIds);
            var lfgStats = (await _context.LfgCards.AsNoTracking()
                    .Where(c => pagedBookingIds.Contains(c.BookingId) && !c.IsDeleted)
                    .Select(c => new
                    {
                        c.Id, c.BookingId, c.CreatedAt,
                        Accepted = c.Participants.Count(p => !p.IsDeleted && p.Status == LfgParticipantStatus.ACCEPTED),
                        CheckedIn = c.Participants.Count(p => !p.IsDeleted && p.IsCheckedIn)
                    }).ToListAsync())
                .GroupBy(c => c.BookingId).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.CreatedAt).First());

            var items = pagedBookings.Select(b =>
            {
                var walkIn = ParseWalkInMetadata(b.DynamicQRCode);
                var court = b.CourtSlot.Court;
                var facility = court.Facility;
                cancellationsMap.TryGetValue(b.Id, out var cancelInfo);
                var ticketParticipants = b.Participants.Where(p => !IsLfgShareRow(p, lfgShareUserIds)).ToList();
                var lfg = lfgStats.GetValueOrDefault(b.Id);

                return new AdminBookingSummaryResponse
                {
                    BookingId = b.Id,
                    BookingStatus = b.Status.ToString(),
                    IsNoShow = b.IsNoShow,
                    IsWalkIn = walkIn.IsWalkIn,
                    FacilityId = facility.Id,
                    FacilityName = facility.Name,
                    OwnerId = facility.OwnerId,
                    OwnerName = facility.Owner.FullName,
                    OwnerPhone = facility.Owner.Phone,
                    CourtId = court.Id,
                    CourtName = court.Name,
                    SportName = court.Category?.Name,
                    CourtSlotId = b.CourtSlotId,
                    StartTime = b.CourtSlot.StartTime,
                    EndTime = b.CourtSlot.EndTime,
                    TotalAmount = b.TotalAmount,
                    HostId = b.HostId,
                    CustomerName = walkIn.IsWalkIn && !string.IsNullOrWhiteSpace(walkIn.CustomerName) ? walkIn.CustomerName : b.Host.FullName,
                    CustomerPhone = walkIn.IsWalkIn && !string.IsNullOrWhiteSpace(walkIn.CustomerPhone) ? walkIn.CustomerPhone : b.Host.Phone,
                    CustomerNote = walkIn.Note,
                    ParticipantCount = ticketParticipants.Count,
                    CheckedInCount = ticketParticipants.Count(p => p.IsCheckedIn),
                    LfgCardId = lfg?.Id,
                    LfgAcceptedCount = lfg?.Accepted ?? 0,
                    LfgCheckedInCount = lfg?.CheckedIn ?? 0,
                    CancellationReason = cancelInfo?.Reason,
                    RefundAmount = cancelInfo?.RefundAmount,
                    PenaltyAmount = cancelInfo?.PenaltyAmount,
                    CreatedAt = b.CreatedAt
                };
            }).ToList();

            return new ApiResponse<AdminBookingListResponse>
            {
                StatusCode = 200,
                Message = totalCount == 0 ? "Không tìm thấy đơn đặt sân nào trên hệ thống" : "Success",
                Data = new AdminBookingListResponse
                {
                    TotalCount = totalCount,
                    Page = page,
                    PageSize = pageSize,
                    TotalPages = (int)Math.Ceiling((double)totalCount / pageSize),
                    TotalActiveRevenue = totalActiveRevenue,
                    PendingCount = pendingCount,
                    PaidCount = paidCount,
                    CheckedInCount = checkedInCount,
                    CancelledCount = cancelledCount,
                    Items = items
                }
            };
        }

        /// <summary>Chi tiết đơn cho Admin: cùng dữ liệu với màn chủ sân (người chơi kèo LFG chỉ nằm ở lfg, giờ check-in / check-out từng người)</summary>
        public Task<ApiResponse<BookingDetailResponse?>> GetAdminBookingDetailAsync(Guid bookingId) =>
            BuildBookingDetailAsync(Guid.Empty, bookingId, asOwner: false, asAdmin: true);

        /// <summary>Khoảng mặc định (ngày) của thống kê đơn Admin khi không truyền ngày</summary>
        internal const int AdminStatsDefaultDays = 30;

        /// <summary>
        /// Thống kê đơn đặt sân toàn hệ thống theo giờ chơi (ngày giờ Việt Nam). Không truyền ngày: 30 ngày gần nhất.
        /// Đếm / cộng bằng truy vấn DB, không tải từng đơn vào bộ nhớ
        /// </summary>
        public async Task<ApiResponse<AdminBookingStatisticsResponse>> GetAdminBookingStatisticsAsync(AdminBookingStatisticsFilterRequest filter)
        {
            filter ??= new AdminBookingStatisticsFilterRequest();
            DateTime dateTo = filter.DateTo?.Date ?? VietnamTime.ToVietnam(DateTimeOffset.UtcNow).Date;
            DateTime dateFrom = filter.DateFrom?.Date ?? dateTo.AddDays(-(AdminStatsDefaultDays - 1));
            if (dateFrom > dateTo)
                return new ApiResponse<AdminBookingStatisticsResponse> { StatusCode = 400, Message = "Ngày bắt đầu không được lớn hơn ngày kết thúc", Data = null };

            var fromUtc = VietnamTime.StartOfDayUtc(dateFrom);
            var toUtc = VietnamTime.StartOfDayUtc(dateTo.AddDays(1));
            var query = _context.Bookings.AsNoTracking().Where(b => b.CourtSlot.StartTime >= fromUtc && b.CourtSlot.StartTime < toUtc);
            if (filter.FacilityId.HasValue) query = query.Where(b => b.CourtSlot.Court.FacilityId == filter.FacilityId.Value);
            if (filter.OwnerId.HasValue) query = query.Where(b => b.CourtSlot.Court.Facility.OwnerId == filter.OwnerId.Value);

            var groups = await query
                .GroupBy(b => new { b.Status, WalkIn = b.DynamicQRCode != null && b.DynamicQRCode.StartsWith("WALKIN|") })
                .Select(g => new { g.Key.Status, g.Key.WalkIn, Count = g.Count(), Amount = g.Sum(b => b.TotalAmount) })
                .ToListAsync();
            static bool Active(BookingStatus st) => st == BookingStatus.PAID || st == BookingStatus.CHECKED_IN;

            int totalBookings = groups.Sum(g => g.Count);
            int walkInCount = groups.Where(g => g.WalkIn).Sum(g => g.Count);
            int paidCount = groups.Where(g => g.Status == BookingStatus.PAID).Sum(g => g.Count);
            int checkedInCount = groups.Where(g => g.Status == BookingStatus.CHECKED_IN).Sum(g => g.Count);
            int cancelledCount = groups.Where(g => g.Status == BookingStatus.CANCELLED).Sum(g => g.Count);
            int activeCount = paidCount + checkedInCount;
            decimal activeRevenue = groups.Where(g => Active(g.Status)).Sum(g => g.Amount);
            decimal walkInRevenue = groups.Where(g => Active(g.Status) && g.WalkIn).Sum(g => g.Amount);

            var bookingIds = query.Select(b => b.Id);
            var cancellationBreakdown = (await _context.BookingCancellations.AsNoTracking()
                    .Where(c => bookingIds.Contains(c.BookingId))
                    .GroupBy(c => c.Reason)
                    .Select(g => new { Reason = g.Key, Count = g.Count(), Refunded = g.Sum(x => x.RefundAmount), Penalty = g.Sum(x => x.PenaltyAmount) })
                    .ToListAsync())
                .GroupBy(x => string.IsNullOrWhiteSpace(x.Reason) ? "Không rõ lý do" : x.Reason!)
                .Select(g => new AdminCancellationReasonBreakdownDto
                {
                    Reason = g.Key,
                    Count = g.Sum(x => x.Count),
                    TotalRefunded = g.Sum(x => x.Refunded),
                    TotalPenalty = g.Sum(x => x.Penalty)
                })
                .OrderByDescending(x => x.Count)
                .ToList();

            var topFacilities = await query
                .GroupBy(b => new
                {
                    b.CourtSlot.Court.FacilityId,
                    FacilityName = b.CourtSlot.Court.Facility.Name,
                    b.CourtSlot.Court.Facility.OwnerId,
                    OwnerName = b.CourtSlot.Court.Facility.Owner.FullName
                })
                .Select(g => new AdminFacilityBookingRankDto
                {
                    FacilityId = g.Key.FacilityId,
                    FacilityName = g.Key.FacilityName,
                    OwnerId = g.Key.OwnerId,
                    OwnerName = g.Key.OwnerName,
                    TotalBookings = g.Count(),
                    ActiveBookings = g.Count(x => x.Status == BookingStatus.PAID || x.Status == BookingStatus.CHECKED_IN),
                    CancelledBookings = g.Count(x => x.Status == BookingStatus.CANCELLED),
                    ActiveRevenue = g.Sum(x => x.Status == BookingStatus.PAID || x.Status == BookingStatus.CHECKED_IN ? x.TotalAmount : 0m)
                })
                .OrderByDescending(f => f.ActiveRevenue)
                .ThenByDescending(f => f.TotalBookings)
                .Take(10)
                .ToListAsync();

            var stats = new AdminBookingStatisticsResponse
            {
                DateFrom = dateFrom,
                DateTo = dateTo,
                TotalBookings = totalBookings,
                OnlineBookingsCount = totalBookings - walkInCount,
                WalkInBookingsCount = walkInCount,
                PaidBookingsCount = paidCount,
                CheckedInBookingsCount = checkedInCount,
                CancelledBookingsCount = cancelledCount,
                CancellationRatePercent = totalBookings > 0 ? Math.Round((decimal)cancelledCount * 100m / totalBookings, 2) : 0m,
                CheckInRatePercent = activeCount > 0 ? Math.Round((decimal)checkedInCount * 100m / activeCount, 2) : 0m,
                GrossBookingVolume = groups.Sum(g => g.Amount),
                ActiveRevenue = activeRevenue,
                OnlineAppRevenue = activeRevenue - walkInRevenue,
                WalkInCounterRevenue = walkInRevenue,
                TotalRefundedAmount = cancellationBreakdown.Sum(x => x.TotalRefunded),
                TotalPenaltyRetainedAmount = cancellationBreakdown.Sum(x => x.TotalPenalty),
                TopFacilities = topFacilities,
                CancellationBreakdown = cancellationBreakdown
            };

            return new ApiResponse<AdminBookingStatisticsResponse> { StatusCode = 200, Message = "Success", Data = stats };
        }

        public async Task<ApiResponse<object?>> AdminCancelBookingAsync(Guid adminId, Guid bookingId, AdminCancelBookingRequest? request)
        {
            decimal refundPctInput = request?.RefundPercentage ?? 100m;
            if (refundPctInput < 0m || refundPctInput > 100m)
            {
                return new ApiResponse<object?>
                {
                    StatusCode = 400,
                    Message = "Tỷ lệ hoàn tiền (RefundPercentage) phải nằm trong khoảng từ 0 đến 100",
                    Data = null
                };
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await LockBookingsAsync(bookingId);
                var booking = await _context.Bookings
                    .Include(b => b.CourtSlot)
                    .Include(b => b.Participants)
                    .FirstOrDefaultAsync(b => b.Id == bookingId);

                if (booking == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

                if (booking.Status == BookingStatus.CANCELLED)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân này đã được hủy trước đó", Data = null };

                string reasonTag = string.IsNullOrWhiteSpace(request?.ReasonTag) ? "Admin xử lý khiếu nại" : request!.ReasonTag;
                string reasonText = !string.IsNullOrWhiteSpace(request?.Reason)
                    ? $"[{reasonTag}] {request!.Reason!.Trim()}"
                    : $"[{reasonTag}] Hủy đơn bởi Quản trị viên hệ thống";

                bool isWalkIn = ParseWalkInMetadata(booking.DynamicQRCode).IsWalkIn;
                decimal refundRatio = refundPctInput / 100m;
                decimal refundAmount = isWalkIn ? 0m : Math.Round(booking.TotalAmount * refundRatio, 0);
                decimal penaltyAmount = isWalkIn ? 0m : (booking.TotalAmount - refundAmount);
                string refundStatus = isWalkIn
                    ? "WALKIN_CANCELLED_BY_ADMIN"
                    : (refundAmount > 0 ? "REFUNDED_BY_ADMIN" : "NO_REFUND_BY_ADMIN");

                var cancelLog = new BookingCancellation
                {
                    Id = Guid.NewGuid(),
                    BookingId = booking.Id,
                    CancelledBy = adminId,
                    Reason = reasonText,
                    RefundAmount = refundAmount,
                    PenaltyAmount = penaltyAmount
                };
                _context.Set<BookingCancellation>().Add(cancelLog);

                if (!isWalkIn)
                {
                    // Tiền còn giữ: hoàn theo tỷ lệ, phần còn lại cho chủ sân. Tiền đã về chủ sân: trừ lại ví chủ sân để hoàn
                    refundAmount = await BookingPayoutHelper.RefundAsync(_context, _walletRepo, _configuration, booking, refundAmount, refundStatus, refundPercent: refundPctInput);
                    penaltyAmount = Math.Max(0, booking.PaidAmount - booking.RefundedAmount);
                    cancelLog.RefundAmount = refundAmount;
                    cancelLog.PenaltyAmount = penaltyAmount;
                }

                booking.Status = BookingStatus.CANCELLED;
                bool lockSlot = request?.LockSlotAfterCancel == true;
                await BookingSlotRelease.ReleaseAsync(_context, booking, lockSlot ? CourtSlotStatus.Maintenance : CourtSlotStatus.Available);

                // Booking của kèo LFG: người tham gia luôn được hoàn 100% (tỷ lệ hoàn của Admin chỉ áp dụng cho tiền sân)
                var lfg = await CancelLinkedLfgAsync(booking.Id, reasonText);

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                if (lfg != null) await LfgCancellationHelper.NotifyAsync(_notificationService, _logger, lfg, "Quản trị viên", reasonText, bookingCancelled: true);

                var adminCancelInfo = await GetBookingNotifyInfoAsync(booking.Id);
                if (adminCancelInfo != null)
                {
                    if (!isWalkIn)
                        await NotifyBookingAsync(booking.HostId, "Đơn đặt sân bị Quản trị viên hủy",
                            $"Đơn tại {adminCancelInfo.FacilityName} - {adminCancelInfo.CourtName} ({PlayTime(adminCancelInfo.StartTime)}) đã bị Quản trị viên hủy. Hoàn {refundPctInput:N0}% ({refundAmount:N0} Điểm) vào ví. {reasonText}", booking.Id);
                    await NotifyBookingAsync(adminCancelInfo.OwnerId, "Một đơn tại sân của bạn bị Quản trị viên hủy",
                        $"Đơn của {adminCancelInfo.HostName} tại {adminCancelInfo.FacilityName} - {adminCancelInfo.CourtName} ({PlayTime(adminCancelInfo.StartTime)}) đã bị Quản trị viên hủy. {reasonText}", booking.Id);
                }

                string lfgMsg = lfg == null ? "" : lfg.RefundedCount > 0 ? $" Kèo LFG của đơn đã bị hủy, hoàn {lfg.TotalRefunded:N0} Điểm cho {lfg.RefundedCount} người tham gia." : " Kèo LFG của đơn đã bị hủy.";
                string message = (isWalkIn
                    ? "Admin đã hủy đơn đặt sân vãng lai thành công."
                    : $"Admin đã hủy đơn đặt sân thành công (Hoàn {refundPctInput:N0}% = {refundAmount:N0} Điểm về ví khách hàng).") + lfgMsg;

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = message,
                    Data = new
                    {
                        bookingId = booking.Id,
                        status = booking.Status.ToString(),
                        slotStatus = booking.CourtSlot?.Status.ToString(),
                        isWalkIn,
                        reason = reasonText,
                        refundPercentage = refundPctInput,
                        refundStatus,
                        refundAmount,
                        penaltyAmount,
                        lfgRefundedParticipants = lfg?.RefundedCount ?? 0,
                        lfgTotalRefunded = lfg?.TotalRefunded ?? 0m
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "AdminCancelBookingAsync failed");
                return new ApiResponse<object?> { StatusCode = 500, Message = "Hệ thống đang gặp sự cố, vui lòng thử lại sau.", Data = null };
            }
        }
    }
}
