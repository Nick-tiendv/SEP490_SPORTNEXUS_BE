using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Hủy kèo LFG do bên thứ ba (chủ sân / Admin) và hoàn 100% tiền người tham gia (mở khóa tiền đang tạm giữ).
    /// Card phải được khóa (SELECT ... FOR UPDATE) trước khi gọi.
    /// Không mở transaction riêng: phải gọi bên trong transaction của luồng gọi, rồi SaveChanges + commit,
    /// sau đó gọi NotifyAsync.
    /// </summary>
    internal static class LfgCancellationHelper
    {
        /// <param name="ChargedFromHost">Phần tiền hoàn chủ kèo phải chịu (phần chủ kèo đã được hoàn khi người chơi check-in, hoặc tiền đã chuyển cho chủ kèo ở dữ liệu cũ)</param>
        internal record Result(Guid CardId, Guid HostId, int RefundedCount, decimal TotalRefunded, decimal ChargedFromHost, List<(Guid UserId, decimal Amount)> Participants);

        /// <param name="bookingRefunded">
        /// Kèo bị hủy vì đơn sân bị hủy và đơn đã được hoàn: phần của người chơi đã check-in (đã gắn vào đơn sân) được hoàn đủ trong
        /// luồng hoàn của đơn sân (BookingPayoutHelper), ở đây chỉ đánh dấu đã hoàn, không hoàn lần 2
        /// </param>
        internal static async Task<Result?> CancelAsync(ApplicationDbContext context, IWalletRepository walletRepo, ILogger logger, LfgCard card, string reason, bool bookingRefunded = false)
        {
            if (card.Status == LfgCardStatus.CANCELLED) return null;

            var now = DateTimeOffset.UtcNow;
            card.Status = LfgCardStatus.CANCELLED;
            card.CancelledAt = now;
            card.CancelReason = reason.Length > 500 ? reason[..500] : reason;

            var participants = await context.LfgParticipants
                .Where(p => p.LfgCardId == card.Id && !p.IsDeleted && p.UserId != null
                    && (p.Status == LfgParticipantStatus.ACCEPTED || p.Status == LfgParticipantStatus.PENDING || p.Status == LfgParticipantStatus.INVITED))
                .ToListAsync();

            // Khóa trước tất cả ví liên quan theo cùng thứ tự để tránh deadlock
            await walletRepo.GetOrCreateWalletsForUpdateAsync(participants.Select(p => p.UserId!.Value).Append(card.HostId));
            var notify = new List<(Guid UserId, decimal Amount)>();
            int refundedCount = 0;
            decimal totalRefunded = 0m;
            decimal chargedFromHost = 0m;

            foreach (var p in participants)
            {
                decimal refund = 0m;
                if (p.Status == LfgParticipantStatus.ACCEPTED && bookingRefunded && p.AmountPaid > 0
                    && p.PaymentStatus is PaymentStatus.RELEASED or PaymentStatus.PAID
                    && await context.BookingParticipants.AnyAsync(b => b.BookingId == card.BookingId && b.UserId == p.UserId && !b.IsDeleted))
                {
                    refund = p.AmountPaid;
                    p.PaymentStatus = PaymentStatus.REFUNDED;
                    p.SettledAt = now;
                    refundedCount++;
                    totalRefunded += refund;
                }
                else if (p.Status == LfgParticipantStatus.ACCEPTED)
                {
                    // Tiền đang tạm giữ được mở khóa cho người chơi. Phần đã tính vào tiền sân (check-in sớm) thì chủ kèo giữ lại phần đó;
                    // dữ liệu cũ đã chuyển cho chủ kèo thì trừ lại ví chủ kèo. Không chặn hoàn tiền nên ví chủ kèo có thể âm và được ghi log.
                    var (result, _) = await LfgEscrowHelper.RefundAsync(context, walletRepo, logger, p, card, allowHostNegative: true);
                    if (result != null && result.Amount > 0)
                    {
                        refund = result.Amount;
                        chargedFromHost += result.ChargedFromHost;
                        refundedCount++;
                        totalRefunded += refund;
                    }
                }

                p.Status = LfgParticipantStatus.CANCELLED;
                p.RespondedAt = now;
                p.QrCode = null; // vé hết hiệu lực
                notify.Add((p.UserId!.Value, refund));
            }

            return new Result(card.Id, card.HostId, refundedCount, totalRefunded, chargedFromHost, notify);
        }

        /// <summary>Gửi thông báo sau khi commit; lỗi gửi thông báo không làm hỏng thao tác hủy</summary>
        internal static async Task NotifyAsync(INotificationService notificationService, ILogger logger, Result result, string cancelledBy, string reason, bool bookingCancelled)
        {
            string what = bookingCancelled ? "đã hủy đơn đặt sân của kèo" : "đã hủy kèo";
            var targets = result.Participants.Select(p => (p.UserId, p.Amount, IsHost: false)).Append((result.HostId, 0m, true));
            foreach (var (userId, amount, isHost) in targets)
            {
                try
                {
                    string body = isHost
                        ? $"{cancelledBy} {what} bạn tạo; kèo bị hủy và {result.RefundedCount} người tham gia đã được hoàn {result.TotalRefunded:N0} Điểm"
                            + (result.ChargedFromHost > 0 ? $" (trong đó {result.ChargedFromHost:N0} Điểm trừ từ ví của bạn vì bạn đã được hoàn phần đó trước đó)" : " từ tiền đang tạm giữ")
                            + $". Lý do: {reason}"
                        : $"{cancelledBy} {what} bạn tham gia." + (amount > 0 ? $" Bạn được hoàn {amount:N0} Điểm." : "") + $" Lý do: {reason}";
                    await notificationService.SendAndLogNotificationAsync(userId, "Kèo đã bị hủy", body, "LFG", NotificationReferenceTypes.LfgCard, result.CardId);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Send LFG cancellation notification failed for user {UserId}", userId);
                }
            }
        }
    }
}
