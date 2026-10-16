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
    /// Hủy kèo LFG do bên thứ ba (chủ sân / Admin) và hoàn 100% tiền người tham gia đã trả cho chủ kèo.
    /// Không mở transaction riêng: phải gọi bên trong transaction của luồng gọi, rồi SaveChanges + commit,
    /// sau đó gọi NotifyAsync.
    /// </summary>
    internal static class LfgCancellationHelper
    {
        internal record Result(Guid CardId, Guid HostId, int RefundedCount, decimal TotalRefunded, List<(Guid UserId, decimal Amount)> Participants);

        internal static async Task<Result?> CancelAsync(ApplicationDbContext context, IWalletRepository walletRepo, ILogger logger, LfgCard card, string reason)
        {
            if (card.Status == LfgCardStatus.CANCELLED) return null;

            var now = DateTimeOffset.UtcNow;
            card.Status = LfgCardStatus.CANCELLED;
            card.CancelledAt = now;
            card.CancelReason = reason.Length > 500 ? reason[..500] : reason;

            var participants = await context.LfgParticipants
                .Where(p => p.LfgCardId == card.Id && !p.IsDeleted && p.UserId != null
                    && (p.Status == LfgParticipantStatus.ACCEPTED || p.Status == LfgParticipantStatus.PENDING))
                .ToListAsync();

            var hostWallet = await walletRepo.GetOrCreateWalletAsync(card.HostId);
            var notify = new List<(Guid UserId, decimal Amount)>();
            int refundedCount = 0;
            decimal totalRefunded = 0m;

            foreach (var p in participants)
            {
                decimal refund = 0m;
                if (p.Status == LfgParticipantStatus.ACCEPTED && p.PaymentStatus == PaymentStatus.PAID && p.AmountPaid > 0)
                {
                    refund = p.AmountPaid;
                    var userWallet = await walletRepo.GetOrCreateWalletAsync(p.UserId!.Value);
                    hostWallet.Balance -= refund;
                    userWallet.Balance += refund;
                    context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.PAYOUT, Amount = refund, Status = "LFG_REFUND", ReferenceId = card.Id });
                    context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = userWallet.Id, Type = TransactionType.REFUND, Amount = refund, Status = "LFG_REFUND", ReferenceId = card.Id });
                    p.PaymentStatus = PaymentStatus.REFUNDED;
                    refundedCount++;
                    totalRefunded += refund;
                }

                p.Status = LfgParticipantStatus.CANCELLED;
                p.RespondedAt = now;
                p.QrCode = null; // vé hết hiệu lực
                notify.Add((p.UserId!.Value, refund));
            }

            // Không chặn hoàn tiền cho người tham gia; nếu ví chủ kèo âm thì ghi log để đối soát
            if (hostWallet.Balance < 0)
                logger.LogWarning("Host wallet {HostId} is negative ({Balance}) after refunding LFG card {CardId}", card.HostId, hostWallet.Balance, card.Id);

            return new Result(card.Id, card.HostId, refundedCount, totalRefunded, notify);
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
                        ? $"{cancelledBy} {what} bạn tạo; kèo bị hủy và {result.RefundedCount} người tham gia đã được hoàn {result.TotalRefunded:N0}đ từ ví của bạn. Lý do: {reason}"
                        : $"{cancelledBy} {what} bạn tham gia." + (amount > 0 ? $" Bạn được hoàn {amount:N0}đ." : "") + $" Lý do: {reason}";
                    await notificationService.SendAndLogNotificationAsync(userId, "Kèo đã bị hủy", body, "LFG");
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Send LFG cancellation notification failed for user {UserId}", userId);
                }
            }
        }
    }
}
