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
        /// <summary>Kèo hết hạn chốt mà chưa đủ người: chủ kèo bị giữ lại % tiền sân này (phí giữ sân cho chủ sân)</summary>
        public static decimal LfgExpiredHostPenaltyPercent => RuntimeSettings.Get(SettingKeys.LfgExpiredHostPenaltyPercent);
        /// <summary>Nhắc chủ kèo trước mốc chốt khoảng này nếu kèo còn thiếu người (mặc định 48h + 6h = 54h trước giờ chơi)</summary>
        public static TimeSpan LfgAbsorbReminderLead => RuntimeSettings.Hours(SettingKeys.LfgAbsorbReminderHours);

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

        public TimeSpan HoldTime => PlatformSettings.BookingComplaintWindow;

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
                        // Kèo chủ kèo đã chốt sớm (tự gánh suất trống): suất nhả ra cũng do chủ kèo gánh, không mở lại
                        if (card.Status != LfgCardStatus.CANCELLED && card.HostAbsorbedAt == null)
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

        /// <summary>
        /// Kèo còn thiếu người khi còn &lt;= 6 giờ trước mốc chốt (mặc định 54 giờ trước giờ chơi): nhắc chủ kèo rằng tới mốc chốt kèo sẽ
        /// tự hủy và chủ kèo chỉ được hoàn 50% tiền sân, hoặc có thể tự gánh suất trống (POST /api/v1/lfgs/{id}/confirm-absorb). Mỗi kèo nhắc 1 lần
        /// </summary>
        public async Task<int> RemindUnfilledLfgHostsAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            var lockAt = now + LfgFillDeadline;
            var due = await _context.LfgCards.AsNoTracking()
                .Where(c => !c.IsDeleted && c.Status == LfgCardStatus.PENDING && c.SlotsNeeded > 0 && c.AbsorbReminderSentAt == null
                    && c.Booking.Status != BookingStatus.CANCELLED
                    && c.Booking.CourtSlot.StartTime > lockAt && c.Booking.CourtSlot.StartTime <= lockAt + LfgAbsorbReminderLead)
                .Select(c => new { c.Id, c.HostId, c.SlotsNeeded, c.PricePerPerson, c.Booking.CourtSlot.StartTime })
                .Take(200).ToListAsync(cancellationToken);

            int reminded = 0;
            foreach (var c in due)
            {
                // Đánh dấu trước khi gửi: worker chạy song song không nhắc 2 lần
                int claimed = await _context.LfgCards.Where(x => x.Id == c.Id && x.AbsorbReminderSentAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.AbsorbReminderSentAt, now), cancellationToken);
                if (claimed == 0) continue;
                await SafeNotifyLfgAsync(c.HostId, "Kèo sắp tới hạn chốt nhưng còn thiếu người",
                    $"Kèo lúc {VietnamTime.Format(c.StartTime)} còn thiếu {c.SlotsNeeded} người. Tới {VietnamTime.Format(c.StartTime - LfgFillDeadline)} nếu chưa đủ, kèo sẽ tự hủy: "
                    + $"người tham gia được hoàn 100%, bạn chỉ được hoàn {100m - LfgExpiredHostPenaltyPercent:0}% tiền sân. "
                    + $"Bạn có thể chốt kèo sớm và tự gánh {c.SlotsNeeded} suất trống (khoảng {c.SlotsNeeded * c.PricePerPerson:N0} Điểm) để vẫn ra sân.", c.Id);
                reminded++;
            }
            return reminded;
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
                    decimal hostRefund, hostPenalty;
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

                        // Hủy luôn đơn sân của chủ kèo: chủ kèo chỉ được hoàn 50% tiền sân (phạt giữ sân), 50% còn lại
                        // chuyển cho chủ sân (trừ phí nền tảng ghi vào PlatformFee) qua BookingPayoutHelper
                        bookingId = card.BookingId;
                        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE", cancellationToken);
                        var booking = await _context.Bookings.Include(b => b.CourtSlot).Include(b => b.Participants)
                            .FirstAsync(b => b.Id == bookingId, cancellationToken);
                        hostRefund = 0;
                        hostPenalty = 0;
                        if (booking.Status != BookingStatus.CANCELLED)
                        {
                            var refundTarget = Math.Round(booking.TotalAmount * (100m - LfgExpiredHostPenaltyPercent) / 100m, 0);
                            hostRefund = await BookingPayoutHelper.RefundAsync(_context, _walletRepo, _configuration, booking, refundTarget, "LFG_EXPIRED");
                            hostPenalty = Math.Max(0, booking.PaidAmount - booking.RefundedAmount);
                            _context.BookingCancellations.Add(new BookingCancellation
                            {
                                Id = Guid.NewGuid(), BookingId = booking.Id, CancelledBy = booking.HostId,
                                Reason = reason, RefundAmount = hostRefund, PenaltyAmount = hostPenalty
                            });
                            booking.Status = BookingStatus.CANCELLED;
                            if (booking.CourtSlot.Status is CourtSlotStatus.Booked or CourtSlotStatus.Locking)
                                await BookingSlotRelease.ReleaseAsync(_context, booking, CourtSlotStatus.Available);
                        }

                        await _context.SaveChangesAsync(cancellationToken);
                        await tx.CommitAsync(cancellationToken);
                    }
                    _context.ChangeTracker.Clear();
                    expired++;

                    if (result != null) await LfgCancellationHelper.NotifyAsync(_notificationService, _logger, result, "Hệ thống", reason, bookingCancelled: true);
                    if ((hostRefund > 0 || hostPenalty > 0) && result != null)
                        await SafeNotifyAsync(result.HostId, "Đơn sân của kèo đã bị hủy",
                            $"Kèo chưa đủ người trước hạn {LfgRules.LockLabel} so với giờ chơi nên đơn đặt sân đã tự hủy. Bạn được hoàn {hostRefund:N0} Điểm "
                            + $"({100m - LfgExpiredHostPenaltyPercent:0}% tiền sân), {hostPenalty:N0} Điểm còn lại là phí giữ sân chuyển cho chủ sân.", NotificationReferenceTypes.Booking, bookingId);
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
                $"Bạn nhận {amount:N0} Điểm cho đơn tại {info.FacilityName} - {info.CourtName} ({VietnamTime.Format(info.StartTime)}).",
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
