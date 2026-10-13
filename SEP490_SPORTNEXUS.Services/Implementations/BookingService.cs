using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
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
    public class BookingService : IBookingService
    {
        private readonly ApplicationDbContext _context;
        private readonly ICourtSlotRepository _slotRepo;
        private readonly IWalletRepository _walletRepo;

        public BookingService(ApplicationDbContext context, ICourtSlotRepository slotRepo, IWalletRepository walletRepo)
        {
            _context = context;
            _slotRepo = slotRepo;
            _walletRepo = walletRepo;
        }

        public async Task<ApiResponse<object?>> CreateBookingAsync(Guid hostId, CreateBookingRequest request)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // 1. Pessimistic Lock
                var slot = await _slotRepo.GetSlotForUpdateAsync(request.CourtSlotId);
                if (slot == null || slot.Status != CourtSlotStatus.Available)
                {
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Sân đã có người đặt hoặc đang bảo trì", Data = null };
                }

                // 2. Check Wallet
                var wallet = await _walletRepo.GetOrCreateWalletAsync(hostId);
                
                // GIẢI PHÁP 3: Host phải thanh toán 100% tiền sân ngay lúc đặt
                if (wallet.Balance < request.TotalAmount)
                {
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Số dư không đủ để thanh toán toàn bộ ca sân", Data = null };
                }

                // 3. Trừ thẳng tiền của Host (Không dùng FrozenBalance nữa vì chốt luôn)
                wallet.Balance -= request.TotalAmount;
                _context.Wallets.Update(wallet);

                // 4. Log Transaction
                _context.Transactions.Add(new Transaction {
                    Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.PAYOUT,
                    Amount = request.TotalAmount, Status = "SUCCESS"
                });

                // 5. Update Slot Status -> BOOKED ngay lập tức
                slot.Status = CourtSlotStatus.Booked;
                _context.CourtSlots.Update(slot);

                // 6. Create Booking
                var booking = new Booking
                {
                    Id = Guid.NewGuid(), HostId = hostId, CourtSlotId = slot.Id,
                    TotalAmount = request.TotalAmount, Status = BookingStatus.PAID
                };
                _context.Bookings.Add(booking);

                // 7. Xử lý logic chia tiền (Split-Payment)
                int totalPeople = 1 + (request.ParticipantIds?.Count ?? 0);
                decimal amountPerPerson = request.TotalAmount / totalPeople;

                // Lưu Host (Đã trả 100% cho hệ thống, nhưng về mặt sổ sách thì chỉ chịu 1 phần)
                _context.BookingParticipants.Add(new BookingParticipant {
                    Id = Guid.NewGuid(), BookingId = booking.Id, UserId = hostId,
                    AmountContributed = amountPerPerson, PaymentStatus = PaymentStatus.PAID
                });

                // Lưu Bạn bè (Đang nợ tiền Host)
                if (request.IsSplitPayment && request.ParticipantIds != null)
                {
                    foreach (var friendId in request.ParticipantIds)
                    {
                        _context.BookingParticipants.Add(new BookingParticipant {
                            Id = Guid.NewGuid(), BookingId = booking.Id, UserId = friendId,
                            AmountContributed = amountPerPerson, PaymentStatus = PaymentStatus.PENDING
                        });
                    }
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return new ApiResponse<object?> { StatusCode = 201, Message = "Đặt sân thành công", Data = new { booking.Id } };
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return new ApiResponse<object?> { StatusCode = 500, Message = "Lỗi hệ thống: " + ex.Message, Data = null };
            }
        }

        public async Task<ApiResponse<object?>> JoinBookingAsync(Guid userId, Guid bookingId)
        {
            // API để bạn bè trả tiền lại cho Host
            using var transaction = await _context.Database.BeginTransactionAsync();
            try 
            {
                var participant = _context.BookingParticipants.FirstOrDefault(p => p.BookingId == bookingId && p.UserId == userId);
                if (participant == null || participant.PaymentStatus == PaymentStatus.PAID) 
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Không tìm thấy yêu cầu góp tiền hoặc bạn đã trả rồi", Data = null };
                
                var booking = _context.Bookings.FirstOrDefault(b => b.Id == bookingId);
                var friendWallet = await _walletRepo.GetOrCreateWalletAsync(userId);
                var hostWallet = await _walletRepo.GetOrCreateWalletAsync(booking!.HostId);

                if (friendWallet.Balance < participant.AmountContributed)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Số dư của bạn không đủ để góp tiền", Data = null };

                // Trừ tiền bạn bè
                friendWallet.Balance -= participant.AmountContributed;
                _context.Transactions.Add(new Transaction {
                    Id = Guid.NewGuid(), WalletId = friendWallet.Id, Type = TransactionType.PAYOUT, Amount = participant.AmountContributed, Status = "SUCCESS", ReferenceId = booking.Id
                });

                // Chuyển thẳng cho Host
                hostWallet.Balance += participant.AmountContributed;
                _context.Transactions.Add(new Transaction {
                    Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.DEPOSIT, Amount = participant.AmountContributed, Status = "SUCCESS", ReferenceId = booking.Id
                });

                // Cập nhật trạng thái
                participant.PaymentStatus = PaymentStatus.PAID;

                _context.Wallets.Update(friendWallet);
                _context.Wallets.Update(hostWallet);
                _context.BookingParticipants.Update(participant);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return new ApiResponse<object?> { StatusCode = 200, Message = "Góp tiền thành công", Data = null };
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return new ApiResponse<object?> { StatusCode = 500, Message = "Lỗi hệ thống: " + ex.Message, Data = null };
            }
        }


        private static readonly Dictionary<int, string> PresetCancellationReasons = new()
        {
            { 1, "Thay đổi lịch trình / Bận việc đột xuất" },
            { 2, "Không đủ người chơi / Đồng đội hủy kèo" },
            { 3, "Thời tiết xấu / Không thuận lợi di chuyển" },
            { 4, "Đặt nhầm ngày, khung giờ hoặc nhầm sân" },
            { 5, "Vấn đề sức khỏe / Chấn thương" }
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

        public async Task<ApiResponse<object?>> CancelBookingAsync(Guid bookingId, Guid userId, CancelBookingRequest? request)
        {
            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var booking = await _context.Bookings
                    .Include(b => b.CourtSlot)
                    .Include(b => b.Participants)
                    .FirstOrDefaultAsync(b => b.Id == bookingId);

                if (booking == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

                if (booking.HostId != userId)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ người tạo đơn (Host) mới có quyền hủy đặt sân", Data = null };

                if (booking.Status == BookingStatus.CANCELLED)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân này đã được hủy trước đó", Data = null };

                string finalReason = ResolveCancellationReason(request);

                // Chính sách hoàn tiền: Hủy trước 24h được hoàn 100%, hủy sau mốc 24h (< 24h) không được hoàn tiền
                var timeDiff = booking.CourtSlot!.StartTime - DateTime.UtcNow;
                bool isEligibleForRefund = timeDiff.TotalHours >= 24;
                decimal refundPct = isEligibleForRefund ? 1.0m : 0m;

                decimal refundAmount = booking.TotalAmount * refundPct;
                decimal penaltyAmount = booking.TotalAmount - refundAmount;
                string refundTransactionStatus = isEligibleForRefund ? "REFUNDED" : "NO_REFUND_LATE_CANCEL";

                var cancelLog = new BookingCancellation
                {
                    Id = Guid.NewGuid(),
                    BookingId = bookingId,
                    CancelledBy = userId,
                    Reason = finalReason,
                    RefundAmount = refundAmount,
                    PenaltyAmount = penaltyAmount
                };
                _context.Set<BookingCancellation>().Add(cancelLog);

                // Cập nhật số dư Ví (nếu được hoàn tiền) và luôn ghi Log lịch sử giao dịch trạng thái hoàn tiền
                var wallet = await _walletRepo.GetOrCreateWalletAsync(booking.HostId);
                if (isEligibleForRefund && refundAmount > 0)
                {
                    wallet.Balance += refundAmount;
                    _context.Wallets.Update(wallet);
                }

                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(),
                    WalletId = wallet.Id,
                    Type = TransactionType.REFUND,
                    Amount = refundAmount,
                    Status = refundTransactionStatus,
                    ReferenceId = booking.Id
                });

                // Cập nhật trạng thái thanh toán của người tham gia (nếu có hoàn tiền)
                if (isEligibleForRefund)
                {
                    foreach (var participant in booking.Participants)
                    {
                        if (participant.PaymentStatus == PaymentStatus.PAID)
                        {
                            participant.PaymentStatus = PaymentStatus.REFUNDED;
                        }
                    }
                }

                booking.Status = BookingStatus.CANCELLED;
                booking.CourtSlot.Status = CourtSlotStatus.Available;

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                string policyMessage = isEligibleForRefund
                    ? $"Hủy đơn thành công (trước 24h). Hoàn tiền 100%: {refundAmount:N0}đ."
                    : $"Hủy đơn thành công (dưới 24h trước giờ chơi nên không được hoàn tiền). Phí phạt: {penaltyAmount:N0}đ.";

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
                        refundAmount,
                        penaltyAmount
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return new ApiResponse<object?> { StatusCode = 500, Message = "Lỗi hệ thống: " + ex.Message, Data = null };
            }
        }

        public async Task<ApiResponse<IEnumerable<BookingSummaryResponse>>> GetMyBookingsAsync(Guid userId, string? status)
        {
            var query = _context.Bookings
                .AsNoTracking()
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Category)
                .Include(b => b.Participants)
                .Where(b => b.HostId == userId || b.Participants.Any(p => p.UserId == userId));

            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<BookingStatus>(status.Trim(), true, out var parsedStatus))
                    return new ApiResponse<IEnumerable<BookingSummaryResponse>> { StatusCode = 400, Message = "Trạng thái không hợp lệ. Hỗ trợ: PENDING, PAID, CHECKED_IN, CANCELLED", Data = null };
                query = query.Where(b => b.Status == parsedStatus);
            }

            var bookings = await query.OrderByDescending(b => b.CreatedAt).ToListAsync();

            var result = bookings.Select(b =>
            {
                var myPart = b.Participants.FirstOrDefault(p => p.UserId == userId);
                var court = b.CourtSlot.Court;
                return new BookingSummaryResponse
                {
                    BookingId = b.Id,
                    MyRole = b.HostId == userId ? "Host" : "Participant",
                    BookingStatus = b.Status.ToString(),
                    FacilityName = court.Facility.Name,
                    FacilityAddress = court.Facility.Address,
                    CourtName = court.Name,
                    SportName = court.Category?.Name,
                    StartTime = b.CourtSlot.StartTime,
                    EndTime = b.CourtSlot.EndTime,
                    TotalAmount = b.TotalAmount,
                    MyAmount = myPart?.AmountContributed ?? 0,
                    MyPaymentStatus = myPart?.PaymentStatus.ToString() ?? PaymentStatus.PAID.ToString(),
                    ParticipantCount = b.Participants.Count,
                    CreatedAt = b.CreatedAt
                };
            }).ToList();

            return new ApiResponse<IEnumerable<BookingSummaryResponse>>
            {
                StatusCode = 200,
                Message = result.Count == 0 ? "Bạn chưa có đơn đặt sân nào" : "Success",
                Data = result
            };
        }

        public async Task<ApiResponse<BookingDetailResponse?>> GetBookingDetailAsync(Guid userId, Guid bookingId)
        {
            var booking = await _context.Bookings
                .AsNoTracking()
                .Include(b => b.Host)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Facility)
                .Include(b => b.CourtSlot).ThenInclude(s => s.Court).ThenInclude(c => c.Category)
                .Include(b => b.Participants).ThenInclude(p => p.User)
                .FirstOrDefaultAsync(b => b.Id == bookingId);

            if (booking == null)
                return new ApiResponse<BookingDetailResponse?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

            bool isHost = booking.HostId == userId;
            if (!isHost && !booking.Participants.Any(p => p.UserId == userId))
                return new ApiResponse<BookingDetailResponse?> { StatusCode = 403, Message = "Bạn không có quyền xem đơn đặt sân này", Data = null };

            var court = booking.CourtSlot.Court;
            var cancel = await _context.Set<BookingCancellation>()
                .AsNoTracking()
                .Where(c => c.BookingId == bookingId)
                .OrderByDescending(c => c.CreatedAt)
                .FirstOrDefaultAsync();

            var detail = new BookingDetailResponse
            {
                BookingId = booking.Id,
                BookingStatus = booking.Status.ToString(),
                MyRole = isHost ? "Host" : "Participant",
                HostId = booking.HostId,
                HostName = booking.Host.FullName,
                FacilityId = court.FacilityId,
                FacilityName = court.Facility.Name,
                FacilityAddress = court.Facility.Address,
                CourtId = court.Id,
                CourtName = court.Name,
                SportName = court.Category?.Name,
                CourtSlotId = booking.CourtSlotId,
                StartTime = booking.CourtSlot.StartTime,
                EndTime = booking.CourtSlot.EndTime,
                TotalAmount = booking.TotalAmount,
                PaidAmount = booking.Participants.Where(p => p.PaymentStatus == PaymentStatus.PAID).Sum(p => p.AmountContributed),
                PendingAmount = booking.Participants.Where(p => p.PaymentStatus == PaymentStatus.PENDING).Sum(p => p.AmountContributed),
                CreatedAt = booking.CreatedAt,
                Participants = booking.Participants
                    .OrderByDescending(p => p.UserId == booking.HostId)
                    .Select(p => new BookingParticipantResponse
                    {
                        UserId = p.UserId,
                        FullName = p.User.FullName,
                        Phone = p.User.Phone,
                        AvatarUrl = p.User.AvatarUrl,
                        IsHost = p.UserId == booking.HostId,
                        AmountContributed = p.AmountContributed,
                        PaymentStatus = p.PaymentStatus.ToString(),
                        IsCheckedIn = p.IsCheckedIn
                    }).ToList(),
                Cancellation = cancel == null ? null : new BookingCancellationInfo
                {
                    Reason = cancel.Reason,
                    RefundAmount = cancel.RefundAmount,
                    PenaltyAmount = cancel.PenaltyAmount,
                    CancelledAt = cancel.CreatedAt
                }
            };

            return new ApiResponse<BookingDetailResponse?> { StatusCode = 200, Message = "Success", Data = detail };
        }

        public async Task<ApiResponse<string?>> GetDynamicQrTicketAsync(Guid userId, Guid bookingId)
        {
            long unixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30; // 30 sec window
            string dynamicQr = $"TICKET_{bookingId}_{userId}_{unixTime}";
            return new ApiResponse<string?> { StatusCode = 200, Message = "Success", Data = dynamicQr };
        }
    }
}
