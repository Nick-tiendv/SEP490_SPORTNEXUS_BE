using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Việc tiền nền định kỳ của đặt sân:
    /// - Hết giờ ca + hạn khiếu nại (mặc định 24 giờ) mà không có khiếu nại đang mở: chuyển tiền đang giữ (FrozenBalance)
    ///   của người chơi sang ví chủ sân. Đơn đang bị khiếu nại thì giữ tiền tới khi Admin xử lý xong
    /// - Kèo LFG chưa đủ người khi còn 2 ngày tới giờ chơi: hủy kèo và hủy đơn sân, hoàn 100% cho mọi người đã trả
    /// Wallet:BookingSettlementHoldHours (mặc định 24) là hạn khiếu nại sau giờ chơi.
    /// </summary>
    public class BookingSettlementService : IBookingSettlementService
    {
        public static TimeSpan LfgFillDeadline => LfgRules.LockBefore;

        private readonly ApplicationDbContext _context;
        private readonly IWalletRepository _walletRepo;
        private readonly IConfiguration _configuration;
        private readonly INotificationService _notificationService;
        private readonly ILogger<BookingSettlementService> _logger;

        public BookingSettlementService(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration,
            INotificationService notificationService, ILogger<BookingSettlementService> logger)
        {
            _context = context;
            _walletRepo = walletRepo;
            _configuration = configuration;
            _notificationService = notificationService;
            _logger = logger;
        }

        public TimeSpan HoldTime => PlatformSettings.BookingComplaintWindow(_configuration);

        public async Task<int> SettleDueAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            var cutoff = now - HoldTime;
            var dueIds = await _context.Bookings.AsNoTracking()
                .Where(b => !b.IsDeleted && b.SettledAt == null
                    && (b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN)
                    && b.CourtSlot.EndTime <= cutoff
                    && (b.DynamicQRCode == null || !b.DynamicQRCode.StartsWith("WALKIN|"))
                    && !_context.SystemReports.Any(r => !r.IsDeleted && r.BookingId == b.Id
                        && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED)))
                .OrderBy(b => b.CourtSlot.EndTime)
                .Select(b => b.Id)
                .Take(200)
                .ToListAsync(cancellationToken);

            int settled = 0;
            foreach (var bookingId in dueIds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    decimal credited;
                    using (var tx = await _context.Database.BeginTransactionAsync(cancellationToken))
                    {
                        // Khóa đơn: worker chạy song song hoặc luồng hủy / hoàn tiền không chốt chồng nhau
                        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE", cancellationToken);
                        var booking = await _context.Bookings.Include(b => b.Participants)
                            .FirstOrDefaultAsync(b => b.Id == bookingId && b.SettledAt == null
                                && (b.Status == BookingStatus.PAID || b.Status == BookingStatus.CHECKED_IN), cancellationToken);
                        if (booking == null)
                        {
                            await tx.RollbackAsync(cancellationToken);
                            continue;
                        }

                        credited = await BookingPayoutHelper.SettleAsync(_context, _walletRepo, _configuration, booking);
                        // Không ai check-in: cả vé đơn lẫn vé kèo LFG gắn với đơn (check-in kèo không đổi trạng thái đơn)
                        booking.IsNoShow = !booking.Participants.Any(p => p.IsCheckedIn)
                            && !await _context.LfgParticipants.AnyAsync(lp => lp.LfgCard.BookingId == booking.Id && lp.IsCheckedIn, cancellationToken);
                        await _context.SaveChangesAsync(cancellationToken);
                        await tx.CommitAsync(cancellationToken);
                    }
                    _context.ChangeTracker.Clear();
                    settled++;

                    if (credited > 0) await NotifyOwnerAsync(bookingId, credited);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    _context.ChangeTracker.Clear();
                    _logger.LogError(ex, "Settle booking {BookingId} failed", bookingId);
                }
            }
            return settled;
        }

        /// <summary>Lời mời đi cùng (INVITED) quá hạn tự xác nhận: nhả suất giữ chỗ cho người khác</summary>
        public async Task<int> ExpireLfgInvitesAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            var cardIds = await _context.LfgParticipants.AsNoTracking()
                .Where(p => !p.IsDeleted && p.Status == LfgParticipantStatus.INVITED && p.InviteExpiresAt <= now)
                .Select(p => p.LfgCardId).Distinct().Take(100).ToListAsync(cancellationToken);

            int expired = 0;
            foreach (var cardId in cardIds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    List<LfgParticipant> rows;
                    Guid hostId;
                    using (var tx = await _context.Database.BeginTransactionAsync(cancellationToken))
                    {
                        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"LfgCards\" WHERE \"Id\" = {cardId} FOR UPDATE", cancellationToken);
                        var card = await _context.LfgCards.FirstAsync(c => c.Id == cardId, cancellationToken);
                        hostId = card.HostId;
                        rows = await _context.LfgParticipants
                            .Where(p => p.LfgCardId == cardId && !p.IsDeleted && p.Status == LfgParticipantStatus.INVITED && p.InviteExpiresAt <= now)
                            .ToListAsync(cancellationToken);
                        foreach (var p in rows)
                        {
                            p.Status = LfgParticipantStatus.DECLINED;
                            p.RespondedAt = now;
                            p.InviteExpiresAt = null;
                        }
                        if (card.Status != LfgCardStatus.CANCELLED)
                        {
                            card.SlotsNeeded = Math.Min(card.TotalSlots, card.SlotsNeeded + rows.Count);
                            if (card.Status == LfgCardStatus.FILLED && card.SlotsNeeded > 0) card.Status = LfgCardStatus.PENDING;
                        }
                        await _context.SaveChangesAsync(cancellationToken);
                        await tx.CommitAsync(cancellationToken);
                    }
                    _context.ChangeTracker.Clear();
                    expired += rows.Count;

                    foreach (var p in rows.Where(r => r.UserId.HasValue))
                    {
                        await SafeNotifyLfgAsync(p.UserId!.Value, "Lời mời vào kèo đã hết hạn", "Bạn chưa xác nhận lời mời vào kèo trong thời hạn nên suất giữ chỗ đã được nhả cho người khác.", cardId);
                        foreach (var target in new[] { p.InvitedById, (Guid?)hostId }.Where(x => x.HasValue).Distinct())
                            await SafeNotifyLfgAsync(target!.Value, "Bạn bè chưa xác nhận vào kèo", "Một người được mời chưa xác nhận trong thời hạn, kèo được mở lại 1 suất.", cardId);
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    _context.ChangeTracker.Clear();
                    _logger.LogError(ex, "Expire LFG invitations of card {CardId} failed", cardId);
                }
            }
            return expired;
        }

        private async Task SafeNotifyLfgAsync(Guid userId, string title, string body, Guid cardId)
        {
            try { await _notificationService.SendAndLogNotificationAsync(userId, title, body, NotificationTypes.Lfg, NotificationReferenceTypes.LfgCard, cardId); }
            catch (Exception ex) { _logger.LogWarning(ex, "Send LFG notification to {UserId} failed", userId); }
        }

        public async Task<int> ExpireUnfilledLfgAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            // Nhả các lời mời quá hạn trước, để kèo được tính đúng số suất còn trống
            await ExpireLfgInvitesAsync(now, cancellationToken);
            var deadline = now + LfgFillDeadline;
            var cardIds = await _context.LfgCards.AsNoTracking()
                .Where(c => !c.IsDeleted && c.Status == LfgCardStatus.PENDING && c.Booking.CourtSlot.StartTime <= deadline
                    && c.Booking.Status != BookingStatus.CANCELLED)
                .Select(c => c.Id)
                .Take(100)
                .ToListAsync(cancellationToken);

            int expired = 0;
            foreach (var cardId in cardIds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    LfgCancellationHelper.Result? result;
                    Guid bookingId;
                    decimal hostRefund;
                    string reason = $"Kèo chưa đủ người trước hạn {LfgRules.LockLabel} so với giờ chơi";
                    using (var tx = await _context.Database.BeginTransactionAsync(cancellationToken))
                    {
                        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"LfgCards\" WHERE \"Id\" = {cardId} FOR UPDATE", cancellationToken);
                        var card = await _context.LfgCards.FirstOrDefaultAsync(c => c.Id == cardId && c.Status == LfgCardStatus.PENDING, cancellationToken);
                        if (card == null)
                        {
                            await tx.RollbackAsync(cancellationToken);
                            continue;
                        }

                        // Hoàn 100% cho người đã vào kèo
                        result = await LfgCancellationHelper.CancelAsync(_context, _walletRepo, _logger, card, reason);

                        // Hủy luôn đơn sân của chủ kèo, hoàn 100% cho người đã trả
                        bookingId = card.BookingId;
                        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE", cancellationToken);
                        var booking = await _context.Bookings.Include(b => b.CourtSlot).Include(b => b.Participants)
                            .FirstAsync(b => b.Id == bookingId, cancellationToken);
                        hostRefund = 0;
                        if (booking.Status != BookingStatus.CANCELLED)
                        {
                            hostRefund = await BookingPayoutHelper.RefundAsync(_context, _walletRepo, _configuration, booking, booking.TotalAmount, "LFG_EXPIRED");
                            _context.BookingCancellations.Add(new BookingCancellation
                            {
                                Id = Guid.NewGuid(), BookingId = booking.Id, CancelledBy = booking.HostId,
                                Reason = reason, RefundAmount = hostRefund, PenaltyAmount = 0
                            });
                            booking.Status = BookingStatus.CANCELLED;
                            if (booking.CourtSlot.Status is CourtSlotStatus.Booked or CourtSlotStatus.Locking)
                                booking.CourtSlot.Status = CourtSlotStatus.Available;
                        }

                        await _context.SaveChangesAsync(cancellationToken);
                        await tx.CommitAsync(cancellationToken);
                    }
                    _context.ChangeTracker.Clear();
                    expired++;

                    if (result != null) await LfgCancellationHelper.NotifyAsync(_notificationService, _logger, result, "Hệ thống", reason, bookingCancelled: true);
                    if (hostRefund > 0 && result != null)
                        await SafeNotifyAsync(result.HostId, "Đơn sân của kèo đã được hoàn tiền",
                            $"Kèo chưa đủ người trước hạn {LfgRules.LockLabel} so với giờ chơi nên đơn đặt sân đã tự hủy. Bạn được hoàn {hostRefund:N0}đ.", NotificationReferenceTypes.Booking, bookingId);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    _context.ChangeTracker.Clear();
                    _logger.LogError(ex, "Expire LFG card {CardId} failed", cardId);
                }
            }
            return expired;
        }

        private async Task NotifyOwnerAsync(Guid bookingId, decimal amount)
        {
            var info = await _context.Bookings.AsNoTracking().Where(b => b.Id == bookingId)
                .Select(b => new { b.CourtSlot.Court.Facility.OwnerId, FacilityName = b.CourtSlot.Court.Facility.Name, CourtName = b.CourtSlot.Court.Name, b.CourtSlot.StartTime })
                .FirstOrDefaultAsync();
            if (info == null) return;
            await SafeNotifyAsync(info.OwnerId, "Đã nhận tiền đặt sân",
                $"Bạn nhận {amount:N0}đ cho đơn tại {info.FacilityName} - {info.CourtName} ({VietnamTime.Format(info.StartTime)}).",
                NotificationReferenceTypes.Booking, bookingId);
        }

        private async Task SafeNotifyAsync(Guid userId, string title, string body, string referenceType, Guid referenceId)
        {
            try
            {
                await _notificationService.SendAndLogNotificationAsync(userId, title, body, NotificationTypes.Wallet, referenceType, referenceId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send wallet notification to {UserId} failed", userId);
            }
        }
    }
}
