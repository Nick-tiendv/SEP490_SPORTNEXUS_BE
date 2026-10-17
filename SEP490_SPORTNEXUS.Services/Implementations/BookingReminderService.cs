using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>Nhắc "sắp tới giờ chơi" cho chủ đơn, bạn đã góp tiền và người chơi đã vào kèo LFG của đơn</summary>
    public class BookingReminderService : IBookingReminderService
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        private readonly ILogger<BookingReminderService> _logger;

        public BookingReminderService(ApplicationDbContext context, INotificationService notificationService, ILogger<BookingReminderService> logger)
        {
            _context = context;
            _notificationService = notificationService;
            _logger = logger;
        }

        public async Task<int> SendDueRemindersAsync(DateTimeOffset now, TimeSpan leadTime, CancellationToken cancellationToken = default)
        {
            var until = now.Add(leadTime);
            var due = await _context.Bookings.AsNoTracking()
                .Where(b => !b.IsDeleted && b.Status == BookingStatus.PAID && b.ReminderSentAt == null
                    && b.CourtSlot.StartTime > now && b.CourtSlot.StartTime <= until)
                .Select(b => new
                {
                    b.Id,
                    b.HostId,
                    FacilityName = b.CourtSlot.Court.Facility.Name,
                    CourtName = b.CourtSlot.Court.Name,
                    b.CourtSlot.StartTime,
                    // Bạn bè đã góp tiền (không tính chủ đơn)
                    Friends = b.Participants.Where(p => p.UserId != b.HostId && !p.IsDeleted && (p.PaymentStatus == PaymentStatus.PAID || p.PaymentStatus == PaymentStatus.HELD)).Select(p => p.UserId).ToList(),
                    // Người đã vào kèo LFG của đơn
                    LfgPlayers = _context.LfgParticipants
                        .Where(p => p.LfgCard.BookingId == b.Id && !p.IsDeleted && !p.LfgCard.IsDeleted
                            && p.LfgCard.Status != LfgCardStatus.CANCELLED && p.Status == LfgParticipantStatus.ACCEPTED && p.UserId != null)
                        .Select(p => p.UserId!.Value)
                        .ToList()
                })
                .ToListAsync(cancellationToken);

            int reminded = 0;
            foreach (var b in due)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Đánh dấu có điều kiện trước khi gửi: nhiều tiến trình cùng chạy cũng chỉ nhắc 1 lần
                int claimed = await _context.Bookings
                    .Where(x => x.Id == b.Id && x.ReminderSentAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReminderSentAt, now), cancellationToken);
                if (claimed == 0) continue;

                var minutes = (int)Math.Ceiling((b.StartTime - now).TotalMinutes);
                var startText = VietnamTime.Format(b.StartTime);
                var body = $"Còn khoảng {minutes} phút nữa tới giờ chơi tại {b.FacilityName} - {b.CourtName} ({startText}). Nhớ mang theo vé QR để check-in.";

                var recipients = new List<Guid> { b.HostId };
                recipients.AddRange(b.Friends);
                recipients.AddRange(b.LfgPlayers);
                foreach (var userId in recipients.Distinct())
                {
                    try
                    {
                        await _notificationService.SendAndLogNotificationAsync(userId, "Sắp tới giờ chơi", body,
                            NotificationTypes.Booking, NotificationReferenceTypes.Booking, b.Id);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Send reminder for booking {BookingId} failed for user {UserId}", b.Id, userId);
                    }
                }
                reminded++;
            }
            return reminded;
        }
    }
}
