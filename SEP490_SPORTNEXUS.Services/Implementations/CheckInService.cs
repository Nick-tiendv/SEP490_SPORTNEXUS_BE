using SEP490_SPORTNEXUS_BE.Services.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    public class CheckInService : ICheckInService
    {
        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly ILogger<CheckInService> _logger;
        private readonly IConfiguration _configuration;

        public CheckInService(ApplicationDbContext context, IWalletRepository walletRepo, ILogger<CheckInService> logger, IConfiguration configuration)
        {
            _context = context;
            _walletRepo = walletRepo;
            _logger = logger;
            _configuration = configuration;
        }

        /// <summary>Được check-in từ trước giờ chơi khoảng này cho tới khi hết ca</summary>
        public static readonly TimeSpan CheckInOpensBefore = TimeSpan.FromHours(1);

        public async Task<ApiResponse<object?>> ScanQrCodeAsync(Guid ownerId, Guid facilityId, string qrCode)
        {
            if (string.IsNullOrWhiteSpace(qrCode))
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Mã QR không được để trống." };
            }

            // Chỉ chủ của cơ sở mới được check-in tại cơ sở đó
            bool ownsFacility = await _context.Facilities.AnyAsync(f => f.Id == facilityId && f.OwnerId == ownerId && !f.IsDeleted);
            if (!ownsFacility)
                return new ApiResponse<object?> { StatusCode = 403, Message = "Bạn không phải chủ của cơ sở này nên không thể check-in tại đây." };

            qrCode = qrCode.Trim();
            using var tx = await _context.Database.BeginTransactionAsync();
            try {
                // 1. Check BookingParticipants: mã QR tĩnh lưu trong DB, hoặc mã động TICKET_{participantId}_{khung 30s}_{chữ ký}
                var bookingQuery = _context.BookingParticipants
                    .Include(x => x.Booking)
                        .ThenInclude(b => b.CourtSlot)
                            .ThenInclude(s => s.Court);
                BookingParticipant? bp;
                if (QrTokens.TryParseDynamic(qrCode, out var participantId, out var window, out var signature))
                {
                    bp = await bookingQuery.FirstOrDefaultAsync(x => x.Id == participantId);
                    if (bp == null || string.IsNullOrEmpty(bp.QrCode)
                        || !QrTokens.VerifyDynamic(bp.Id, bp.QrCode, window, signature, BookingService.QrSigningKey(_configuration)))
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Mã QR không hợp lệ hoặc đã hết hạn, vui lòng mở lại vé trên ứng dụng." };
                }
                else
                {
                    bp = await bookingQuery.FirstOrDefaultAsync(x => x.QrCode == qrCode);
                }

                if (bp != null) {
                    if (bp.Booking.Status == Repositories.Enums.BookingStatus.CANCELLED || bp.IsDeleted)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân này đã bị hủy, không thể check-in!" };
                    if (bp.Booking.Status == Repositories.Enums.BookingStatus.PENDING)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn chia tiền chưa góp đủ, chưa thể check-in!" };

                    if (bp.Booking.CourtSlot?.Court != null && bp.Booking.CourtSlot.Court.FacilityId != facilityId)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Vé đặt sân này không thuộc cụm sân hiện tại!" };

                    if (bp.IsCheckedIn) return new ApiResponse<object?> { StatusCode = 400, Message = "Vé cá nhân này đã được điểm danh!" };
                    var timeError = CheckTimeWindow(bp.Booking.CourtSlot!.StartTime, bp.Booking.CourtSlot.EndTime);
                    if (timeError != null) return new ApiResponse<object?> { StatusCode = 400, Message = timeError };
                    bp.IsCheckedIn = true;
                    _context.BookingParticipants.Update(bp);

                    if (bp.Booking.Status == Repositories.Enums.BookingStatus.PAID)
                    {
                        bp.Booking.Status = Repositories.Enums.BookingStatus.CHECKED_IN;
                        _context.Bookings.Update(bp.Booking);
                    }

                    _context.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facilityId, BookingParticipantId = bp.Id });
                    await _context.SaveChangesAsync(); await tx.CommitAsync();
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Check-in Booking thành công!" };
                }

                // 2. Check LfgParticipants
                var lp = await _context.LfgParticipants
                    .Include(x => x.LfgCard)
                        .ThenInclude(c => c.Booking)
                            .ThenInclude(b => b.CourtSlot)
                                .ThenInclude(s => s.Court)
                    .FirstOrDefaultAsync(x => x.QrCode == qrCode && !x.IsDeleted);
                if (lp != null) {
                    // Khóa dòng kèo (cùng thứ tự với rời kèo / hủy kèo / job chuyển tiền) rồi đọc lại trạng thái người chơi
                    await _context.LfgCards.FromSqlInterpolated($"SELECT * FROM \"LfgCards\" WHERE \"Id\" = {lp.LfgCardId} FOR UPDATE").FirstAsync();
                    await _context.Entry(lp).ReloadAsync();
                    await _context.Entry(lp.LfgCard).ReloadAsync();

                    if (lp.Status != Repositories.Enums.LfgParticipantStatus.ACCEPTED || lp.LfgCard.Status == Repositories.Enums.LfgCardStatus.CANCELLED)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Vé LFG không còn hiệu lực (kèo đã hủy hoặc người chơi đã rời kèo)!" };

                    if (lp.LfgCard.Booking.CourtSlot.Court.FacilityId != facilityId)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Vé LFG này không thuộc cụm sân hiện tại!" };

                    if (lp.IsCheckedIn) return new ApiResponse<object?> { StatusCode = 400, Message = "Vé cá nhân này đã được điểm danh!" };
                    // Check-in kèo chuyển tiền tạm giữ cho chủ kèo nên chỉ cho phép khi đã gần giờ chơi
                    var lfgTimeError = CheckTimeWindow(lp.LfgCard.Booking.CourtSlot.StartTime, lp.LfgCard.Booking.CourtSlot.EndTime);
                    if (lfgTimeError != null) return new ApiResponse<object?> { StatusCode = 400, Message = lfgTimeError };
                    lp.IsCheckedIn = true;
                    _context.LfgParticipants.Update(lp);
                    _context.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facilityId, LfgParticipantId = lp.Id });

                    // Người chơi đã có mặt -> chuyển tiền đang tạm giữ cho chủ kèo
                    bool released = await LfgEscrowHelper.ReleaseAsync(_context, _walletRepo, _logger, lp, lp.LfgCard);
                    await _context.SaveChangesAsync(); await tx.CommitAsync();
                    return new ApiResponse<object?>
                    {
                        StatusCode = 200,
                        Message = released && lp.AmountPaid > 0
                            ? $"Check-in LFG thành công! Đã chuyển {lp.AmountPaid:N0}đ tạm giữ cho chủ kèo."
                            : "Check-in LFG thành công!"
                    };
                }

                // 3. Check TournamentParticipants
                var tp = await _context.TournamentParticipants.Include(x => x.Tournament).FirstOrDefaultAsync(x => x.QrCode == qrCode && !x.IsDeleted);
                if (tp != null) {
                    if (tp.Tournament.FacilityId != facilityId)
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Vé giải đấu này không thuộc cụm sân hiện tại!" };
                    if (tp.IsCheckedIn || tp.PaymentStatus == Repositories.Enums.PaymentStatus.CHECKED_IN) return new ApiResponse<object?> { StatusCode = 400, Message = "Vé cá nhân này đã được điểm danh!" };
                    tp.IsCheckedIn = true;
                    tp.PaymentStatus = Repositories.Enums.PaymentStatus.CHECKED_IN;
                    _context.TournamentParticipants.Update(tp);
                    _context.CheckInLogs.Add(new CheckInLog { Id = Guid.NewGuid(), FacilityId = facilityId, TournamentParticipantId = tp.Id });
                    await _context.SaveChangesAsync(); await tx.CommitAsync();
                    return new ApiResponse<object?> { StatusCode = 200, Message = "Check-in Giải đấu thành công!" };
                }

                return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy mã QR hợp lệ." };
            } catch (Exception ex) {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Check-in scan failed at facility {FacilityId}", facilityId);
                return new ApiResponse<object?> { StatusCode = 500, Message = "Check-in thất bại, vui lòng thử lại sau." };
            }
        }

        internal static string? CheckTimeWindow(DateTimeOffset start, DateTimeOffset end)
        {
            var now = DateTimeOffset.UtcNow;
            if (now < start - CheckInOpensBefore)
                return $"Chưa tới giờ check-in. Chỉ được check-in từ {VietnamTime.Format(start - CheckInOpensBefore)} (trước giờ chơi {CheckInOpensBefore.TotalMinutes:0} phút).";
            if (now > end) return "Ca chơi đã kết thúc, không thể check-in.";
            return null;
        }

        public async Task<ApiResponse<object?>> RateFairPlayAsync(Guid reviewerId, Guid revieweeId, Guid contextId, int score, string comment)
        {
            if (score < 1 || score > 5) return new ApiResponse<object?> { StatusCode = 400, Message = "Điểm đánh giá phải từ 1 đến 5." };
            if (reviewerId == revieweeId) return new ApiResponse<object?> { StatusCode = 400, Message = "Không thể tự đánh giá bản thân." };
            if (await _context.FairPlayRatings.AnyAsync(r => r.ReviewerId == reviewerId && r.RevieweeId == revieweeId && r.ContextId == contextId && !r.IsDeleted))
                return new ApiResponse<object?> { StatusCode = 409, Message = "Bạn đã đánh giá người chơi này trong trận này rồi." };

            // Bảo vệ "Tấm khiên": Bắt buộc cả 2 phải có IsCheckedIn == true ở LFG hoặc Booking đó
            bool hasValidInteraction = await _context.LfgParticipants.AnyAsync(p => p.LfgCardId == contextId && p.UserId == reviewerId && p.IsCheckedIn) 
                                    && await _context.LfgParticipants.AnyAsync(p => p.LfgCardId == contextId && p.UserId == revieweeId && p.IsCheckedIn);
            
            if (!hasValidInteraction) {
                hasValidInteraction = await _context.BookingParticipants.AnyAsync(p => p.BookingId == contextId && p.UserId == reviewerId && p.IsCheckedIn) 
                                   && await _context.BookingParticipants.AnyAsync(p => p.BookingId == contextId && p.UserId == revieweeId && p.IsCheckedIn);
            }

            if (!hasValidInteraction) return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ những người cùng Check-in tại sân mới được đánh giá thái độ nhau!" };

            var rating = new FairPlayRating { Id = Guid.NewGuid(), ReviewerId = reviewerId, RevieweeId = revieweeId, ContextId = contextId, Score = score, Comment = comment };
            _context.FairPlayRatings.Add(rating);
            
            // Tính lại điểm
            await FairPlayRules.RecomputeAsync(_context, revieweeId, newRatingScore: score);

            await _context.SaveChangesAsync();
            return new ApiResponse<object?> { StatusCode = 201, Message = "Đánh giá thành công!" };
        }
    }
}