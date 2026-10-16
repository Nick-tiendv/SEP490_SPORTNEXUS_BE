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
            if (request == null)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Dữ liệu đặt sân không hợp lệ", Data = null };
            }

            int numberOfSlots = request.NumberOfSlots <= 0 ? 1 : request.NumberOfSlots;
            if (numberOfSlots > 24)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Số lượng ca liên tiếp tối đa trong 1 lần đặt là 24 ca", Data = null };
            }

            // Tập hợp các slot gốc (seed slots) từ CourtSlotId đơn lẻ và/hoặc danh sách CourtSlotIds
            var seedSlotIds = new List<Guid>();
            if (request.CourtSlotId.HasValue && request.CourtSlotId.Value != Guid.Empty)
            {
                seedSlotIds.Add(request.CourtSlotId.Value);
            }
            if (request.CourtSlotIds != null && request.CourtSlotIds.Count > 0)
            {
                seedSlotIds.AddRange(request.CourtSlotIds.Where(id => id != Guid.Empty));
            }
            seedSlotIds = seedSlotIds.Distinct().ToList();

            if (seedSlotIds.Count == 0)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng chọn ít nhất 1 ca sân (courtSlotId hoặc courtSlotIds)", Data = null };
            }

            // Mở rộng danh sách slot nếu người chơi chọn đặt nhiều ca liên tiếp (NumberOfSlots > 1, mỗi slot 1 tiếng)
            var targetSlotIds = new List<Guid>();
            foreach (var seedId in seedSlotIds)
            {
                if (numberOfSlots > 1)
                {
                    var seedSlot = await _context.CourtSlots
                        .AsNoTracking()
                        .FirstOrDefaultAsync(s => s.Id == seedId);

                    if (seedSlot == null)
                    {
                        return new ApiResponse<object?> { StatusCode = 404, Message = $"Không tìm thấy ca sân ({seedId})", Data = null };
                    }

                    var consecutiveSlots = await _context.CourtSlots
                        .AsNoTracking()
                        .Where(s => s.CourtId == seedSlot.CourtId && s.StartTime >= seedSlot.StartTime)
                        .OrderBy(s => s.StartTime)
                        .Take(numberOfSlots)
                        .ToListAsync();

                    if (consecutiveSlots.Count < numberOfSlots)
                    {
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = $"Không đủ {numberOfSlots} ca liên tiếp từ khung giờ {seedSlot.StartTime:HH:mm dd/MM/yyyy} (chỉ còn {consecutiveSlots.Count} ca được tạo trên sân này)",
                            Data = null
                        };
                    }

                    for (int i = 1; i < consecutiveSlots.Count; i++)
                    {
                        if (consecutiveSlots[i].StartTime != consecutiveSlots[i - 1].EndTime)
                        {
                            return new ApiResponse<object?>
                            {
                                StatusCode = 400,
                                Message = $"Các ca từ {seedSlot.StartTime:HH:mm dd/MM/yyyy} không liên tiếp nhau (bị ngắt quãng giữa {consecutiveSlots[i - 1].EndTime:HH:mm} và {consecutiveSlots[i].StartTime:HH:mm})",
                                Data = null
                            };
                        }
                    }

                    targetSlotIds.AddRange(consecutiveSlots.Select(s => s.Id));
                }
                else
                {
                    targetSlotIds.Add(seedId);
                }
            }

            // Sắp xếp theo GUID cố định khi lock để tránh Deadlock khi nhiều người đặt cùng lúc
            var sortedSlotIdsToLock = targetSlotIds.Distinct().OrderBy(id => id).ToList();

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // 1. Pessimistic Lock toàn bộ các ca sân cần đặt
                var lockedSlots = new List<SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities.CourtSlot>();
                var now = DateTimeOffset.UtcNow;

                foreach (var slotId in sortedSlotIdsToLock)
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
                            Message = $"Ca sân ({slot.StartTime:HH:mm} - {slot.EndTime:HH:mm} ngày {slot.StartTime:dd/MM/yyyy}) đã qua giờ bắt đầu, không thể đặt",
                            Data = null
                        };
                    }

                    if (slot.Status != CourtSlotStatus.Available)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?>
                        {
                            StatusCode = 400,
                            Message = $"Ca sân ({slot.StartTime:HH:mm} - {slot.EndTime:HH:mm} ngày {slot.StartTime:dd/MM/yyyy}) đã có người đặt hoặc đang bảo trì",
                            Data = null
                        };
                    }

                    if (slot.Price < 0)
                    {
                        await transaction.RollbackAsync();
                        return new ApiResponse<object?> { StatusCode = 400, Message = "Giá ca sân trong hệ thống không hợp lệ", Data = null };
                    }

                    lockedSlots.Add(slot);
                }

                // Sắp xếp lại theo thứ tự thời gian tăng dần
                lockedSlots = lockedSlots.OrderBy(s => s.StartTime).ToList();

                // 2. BẢO MẬT GIÁ TIỀN: Tự tính tổng tiền từ giá gốc của CourtSlot trong DB (bỏ qua request.TotalAmount từ Client)
                decimal grandTotalAmount = lockedSlots.Sum(s => s.Price);

                // 3. Kiểm tra danh sách bạn bè góp tiền (nếu bật IsSplitPayment)
                var friendIds = (request.IsSplitPayment && request.ParticipantIds != null)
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

                // 4. Kiểm tra số dư Ví của Host (Host ứng trước 100% tổng tiền các ca sân)
                var wallet = await _walletRepo.GetOrCreateWalletAsync(hostId);
                if (wallet.Balance < grandTotalAmount)
                {
                    await transaction.RollbackAsync();
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = $"Số dư không đủ để thanh toán {lockedSlots.Count} ca sân (Cần {grandTotalAmount:N0}đ, số dư hiện tại {wallet.Balance:N0}đ)",
                        Data = null
                    };
                }

                // 5. Trừ tiền ví của Host
                wallet.Balance -= grandTotalAmount;
                _context.Wallets.Update(wallet);

                int totalPeople = 1 + friendIds.Count;
                var createdBookings = new List<Booking>();

                // 6. Tạo Booking, cập nhật trạng thái từng Slot -> Booked và chia tiền từng ca
                foreach (var slot in lockedSlots)
                {
                    decimal slotPrice = slot.Price;
                    decimal amountPerFriend = totalPeople > 1 ? Math.Round(slotPrice / totalPeople, 0) : 0m;
                    decimal hostShare = slotPrice - (amountPerFriend * friendIds.Count);

                    slot.Status = CourtSlotStatus.Booked;
                    _context.CourtSlots.Update(slot);

                    var booking = new Booking
                    {
                        Id = Guid.NewGuid(),
                        HostId = hostId,
                        CourtSlotId = slot.Id,
                        TotalAmount = slotPrice,
                        Status = BookingStatus.PAID,
                        CreatedAt = DateTimeOffset.UtcNow
                    };
                    _context.Bookings.Add(booking);
                    createdBookings.Add(booking);

                    // Log Transaction thanh toán cho từng Booking
                    _context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(),
                        WalletId = wallet.Id,
                        Type = TransactionType.PAYOUT,
                        Amount = slotPrice,
                        Status = "SUCCESS",
                        ReferenceId = booking.Id
                    });

                    // Lưu Host vào BookingParticipants (có sẵn mã QR định danh)
                    _context.BookingParticipants.Add(new BookingParticipant
                    {
                        Id = Guid.NewGuid(),
                        BookingId = booking.Id,
                        UserId = hostId,
                        AmountContributed = hostShare,
                        PaymentStatus = PaymentStatus.PAID,
                        QrCode = $"BOOKING_{booking.Id}_{hostId}"
                    });

                    // Lưu danh sách bạn bè (nếu chia tiền)
                    foreach (var friendId in friendIds)
                    {
                        _context.BookingParticipants.Add(new BookingParticipant
                        {
                            Id = Guid.NewGuid(),
                            BookingId = booking.Id,
                            UserId = friendId,
                            AmountContributed = amountPerFriend,
                            PaymentStatus = PaymentStatus.PENDING,
                            QrCode = $"BOOKING_{booking.Id}_{friendId}"
                        });
                    }
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                var firstBooking = createdBookings.First();
                return new ApiResponse<object?>
                {
                    StatusCode = 201,
                    Message = lockedSlots.Count == 1
                        ? $"Đặt sân thành công! Đã thanh toán {grandTotalAmount:N0}đ."
                        : $"Đặt thành công {lockedSlots.Count} ca sân! Tổng thanh toán: {grandTotalAmount:N0}đ.",
                    Data = new
                    {
                        id = firstBooking.Id,
                        bookingIds = createdBookings.Select(b => b.Id).ToList(),
                        totalSlots = lockedSlots.Count,
                        totalAmountPaid = grandTotalAmount,
                        remainingBalance = wallet.Balance,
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
                return new ApiResponse<object?> { StatusCode = 500, Message = "Lỗi hệ thống: " + ex.Message, Data = null };
            }
        }

        public async Task<ApiResponse<object?>> JoinBookingAsync(Guid userId, Guid bookingId)
        {
            // API để bạn bè trả tiền lại cho Host
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var booking = await _context.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId);
                if (booking == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

                if (booking.Status == BookingStatus.CANCELLED)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân này đã bị hủy, không thể góp tiền", Data = null };

                var participant = await _context.BookingParticipants
                    .FirstOrDefaultAsync(p => p.BookingId == bookingId && p.UserId == userId);

                if (participant == null || participant.PaymentStatus == PaymentStatus.PAID)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Không tìm thấy yêu cầu góp tiền hoặc bạn đã trả rồi", Data = null };

                var friendWallet = await _walletRepo.GetOrCreateWalletAsync(userId);
                var hostWallet = await _walletRepo.GetOrCreateWalletAsync(booking.HostId);

                if (friendWallet.Balance < participant.AmountContributed)
                    return new ApiResponse<object?> { StatusCode = 400, Message = $"Số dư của bạn không đủ để góp tiền (Cần {participant.AmountContributed:N0}đ)", Data = null };

                // Trừ tiền bạn bè
                friendWallet.Balance -= participant.AmountContributed;
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(),
                    WalletId = friendWallet.Id,
                    Type = TransactionType.PAYOUT,
                    Amount = participant.AmountContributed,
                    Status = "SUCCESS",
                    ReferenceId = booking.Id
                });

                // Chuyển thẳng cho Host
                hostWallet.Balance += participant.AmountContributed;
                _context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(),
                    WalletId = hostWallet.Id,
                    Type = TransactionType.DEPOSIT,
                    Amount = participant.AmountContributed,
                    Status = "SUCCESS",
                    ReferenceId = booking.Id
                });

                // Cập nhật trạng thái và đảm bảo có mã QR
                participant.PaymentStatus = PaymentStatus.PAID;
                participant.QrCode ??= $"BOOKING_{booking.Id}_{userId}";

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

        public async Task<ApiResponse<object?>> AddParticipantsAsync(Guid hostId, Guid bookingId, AddBookingParticipantsRequest request)
        {
            if (request?.ParticipantIds == null || request.ParticipantIds.Count == 0)
            {
                return new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng chọn ít nhất 1 người bạn để mời vào đơn đặt sân", Data = null };
            }

            using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var booking = await _context.Bookings
                    .Include(b => b.CourtSlot)
                    .Include(b => b.Participants)
                    .FirstOrDefaultAsync(b => b.Id == bookingId);

                if (booking == null)
                    return new ApiResponse<object?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

                if (booking.HostId != hostId)
                    return new ApiResponse<object?> { StatusCode = 403, Message = "Chỉ người tạo đơn (Host) mới có quyền mời thêm bạn bè", Data = null };

                if (booking.Status == BookingStatus.CANCELLED)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân đã hủy, không thể thêm người tham gia", Data = null };

                if (booking.CourtSlot != null && booking.CourtSlot.EndTime <= DateTimeOffset.UtcNow)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Ca sân đã kết thúc, không thể thêm người tham gia", Data = null };

                // Không cho phép chia lại tiền nếu đã có bạn bè thanh toán trước đó
                bool anyFriendAlreadyPaid = booking.Participants.Any(p => p.UserId != hostId && p.PaymentStatus == PaymentStatus.PAID);
                if (anyFriendAlreadyPaid)
                {
                    return new ApiResponse<object?>
                    {
                        StatusCode = 400,
                        Message = "Không thể chia lại tiền vì đã có thành viên hoàn tất góp tiền trước đó",
                        Data = null
                    };
                }

                var existingUserIds = booking.Participants.Select(p => p.UserId).ToHashSet();
                var newFriendIds = request.ParticipantIds
                    .Where(id => id != Guid.Empty && !existingUserIds.Contains(id))
                    .Distinct()
                    .ToList();

                if (newFriendIds.Count == 0)
                {
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Tất cả người chơi được chọn đều đã có trong danh sách tham gia", Data = null };
                }

                var validAccountsCount = await _context.Accounts.CountAsync(a => newFriendIds.Contains(a.Id) && a.IsActive);
                if (validAccountsCount != newFriendIds.Count)
                {
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Một hoặc nhiều tài khoản được mời không tồn tại hoặc đã bị khóa", Data = null };
                }

                // Thêm người mới vào danh sách
                foreach (var friendId in newFriendIds)
                {
                    var newParticipant = new BookingParticipant
                    {
                        Id = Guid.NewGuid(),
                        BookingId = booking.Id,
                        UserId = friendId,
                        AmountContributed = 0,
                        PaymentStatus = PaymentStatus.PENDING,
                        QrCode = $"BOOKING_{booking.Id}_{friendId}"
                    };
                    booking.Participants.Add(newParticipant);
                    _context.BookingParticipants.Add(newParticipant);
                }

                // Chia đều lại tiền cho tổng số người (Host + toàn bộ bạn bè)
                int totalPeople = booking.Participants.Count;
                int friendCount = totalPeople - 1;
                decimal amountPerFriend = friendCount > 0 ? Math.Round(booking.TotalAmount / totalPeople, 0) : 0m;
                decimal hostShare = booking.TotalAmount - (amountPerFriend * friendCount);

                foreach (var p in booking.Participants)
                {
                    if (p.UserId == hostId)
                    {
                        p.AmountContributed = hostShare;
                    }
                    else
                    {
                        p.AmountContributed = amountPerFriend;
                    }
                }

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return new ApiResponse<object?>
                {
                    StatusCode = 200,
                    Message = $"Đã thêm {newFriendIds.Count} người bạn vào đơn và cập nhật mức chia tiền ({amountPerFriend:N0}đ/người)",
                    Data = new
                    {
                        bookingId = booking.Id,
                        totalParticipants = totalPeople,
                        amountPerPerson = amountPerFriend,
                        hostShare
                    }
                };
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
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

                if (booking.Status == BookingStatus.CHECKED_IN)
                    return new ApiResponse<object?> { StatusCode = 400, Message = "Đơn đặt sân đã check-in, không thể hủy", Data = null };

                string finalReason = ResolveCancellationReason(request);

                // Chính sách hoàn tiền: Hủy trước 24h được hoàn 100%, hủy sau mốc 24h (< 24h) không được hoàn tiền
                var timeDiff = booking.CourtSlot!.StartTime - DateTimeOffset.UtcNow;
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

                var hostWallet = await _walletRepo.GetOrCreateWalletAsync(booking.HostId);

                if (isEligibleForRefund && refundAmount > 0)
                {
                    // Hoàn tiền cho từng người bạn đã góp tiền (vì khi JoinBooking họ đã chuyển tiền sang ví Host)
                    decimal totalRefundedToFriends = 0m;
                    var paidFriends = booking.Participants
                        .Where(p => p.UserId != booking.HostId && p.PaymentStatus == PaymentStatus.PAID && p.AmountContributed > 0)
                        .ToList();

                    foreach (var friendPart in paidFriends)
                    {
                        var friendWallet = await _walletRepo.GetOrCreateWalletAsync(friendPart.UserId);
                        friendWallet.Balance += friendPart.AmountContributed;
                        _context.Wallets.Update(friendWallet);

                        _context.Transactions.Add(new Transaction
                        {
                            Id = Guid.NewGuid(),
                            WalletId = friendWallet.Id,
                            Type = TransactionType.REFUND,
                            Amount = friendPart.AmountContributed,
                            Status = refundTransactionStatus,
                            ReferenceId = booking.Id
                        });

                        friendPart.PaymentStatus = PaymentStatus.REFUNDED;
                        totalRefundedToFriends += friendPart.AmountContributed;
                    }

                    // Phần còn lại hoàn về ví Host (đúng bằng số tiền thực tế Host đã bỏ ra sau khi trừ phần bạn bè đã trả cho Host)
                    decimal hostRefundAmount = Math.Max(0m, refundAmount - totalRefundedToFriends);
                    if (hostRefundAmount > 0)
                    {
                        hostWallet.Balance += hostRefundAmount;
                        _context.Wallets.Update(hostWallet);
                    }

                    _context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(),
                        WalletId = hostWallet.Id,
                        Type = TransactionType.REFUND,
                        Amount = hostRefundAmount,
                        Status = refundTransactionStatus,
                        ReferenceId = booking.Id
                    });

                    var hostPart = booking.Participants.FirstOrDefault(p => p.UserId == booking.HostId);
                    if (hostPart != null)
                    {
                        hostPart.PaymentStatus = PaymentStatus.REFUNDED;
                    }
                }
                else
                {
                    // Hủy sát giờ (< 24h): Ghi log giao dịch hoàn tiền = 0đ
                    _context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(),
                        WalletId = hostWallet.Id,
                        Type = TransactionType.REFUND,
                        Amount = 0m,
                        Status = refundTransactionStatus,
                        ReferenceId = booking.Id
                    });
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
                .Include(b => b.Participants)
                .Where(b => (b.HostId == userId || b.Participants.Any(p => p.UserId == userId))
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
            var booking = await _context.Bookings
                .Include(b => b.Participants)
                .FirstOrDefaultAsync(b => b.Id == bookingId);

            if (booking == null)
                return new ApiResponse<string?> { StatusCode = 404, Message = "Không tìm thấy đơn đặt sân", Data = null };

            if (booking.Status == BookingStatus.CANCELLED)
                return new ApiResponse<string?> { StatusCode = 400, Message = "Đơn đặt sân đã bị hủy, không thể lấy vé QR", Data = null };

            var participant = booking.Participants.FirstOrDefault(p => p.UserId == userId);
            if (participant == null)
                return new ApiResponse<string?> { StatusCode = 403, Message = "Bạn không có tên trong danh sách tham gia đơn đặt sân này", Data = null };

            if (string.IsNullOrWhiteSpace(participant.QrCode))
            {
                participant.QrCode = $"BOOKING_{bookingId}_{userId}";
                _context.BookingParticipants.Update(participant);
                await _context.SaveChangesAsync();
            }

            long unixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30; // 30 sec window
            string dynamicQr = $"TICKET_{bookingId}_{userId}_{unixTime}";
            return new ApiResponse<string?> { StatusCode = 200, Message = "Success", Data = dynamicQr };
        }
    }
}
