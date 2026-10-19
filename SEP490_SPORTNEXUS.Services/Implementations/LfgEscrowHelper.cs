using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Tạm giữ tiền LFG (escrow) bằng Wallet.FrozenBalance:
    /// - Vào kèo: Balance người chơi -> FrozenBalance người chơi (HELD), chủ kèo chưa nhận gì.
    /// - Rời / bị loại / kèo bị hủy: FrozenBalance -> Balance người chơi (REFUNDED), không phụ thuộc ví chủ kèo.
    /// - Check-in hoặc quá giờ chơi: FrozenBalance người chơi -> Balance chủ kèo (RELEASED).
    /// Mọi thao tác khóa ví (SELECT ... FOR UPDATE) và không tự mở transaction: phải gọi bên trong transaction
    /// của luồng gọi, sau khi đã khóa dòng kèo, rồi luồng gọi SaveChanges + commit.
    /// </summary>
    internal static class LfgEscrowHelper
    {
        internal const string HoldStatus = "LFG_HOLD";
        internal const string RefundStatus = "LFG_REFUND";
        internal const string ReleaseStatus = "LFG_RELEASE";

        internal record RefundResult(decimal Amount, decimal ChargedFromHost);

        /// <summary>Tạm giữ PricePerPerson trong ví người chơi; trả về thông báo lỗi nếu không đủ số dư</summary>
        internal static Task<string?> HoldAsync(ApplicationDbContext context, IWalletRepository walletRepo, LfgCard card, LfgParticipant participant, Guid userId)
            => HoldAmountAsync(context, walletRepo, card, participant, userId, card.PricePerPerson);

        /// <summary>Tạm giữ một số tiền bất kỳ (vd phần của mình + phần trả hộ bạn bè) trong ví người chơi</summary>
        internal static async Task<string?> HoldAmountAsync(ApplicationDbContext context, IWalletRepository walletRepo, LfgCard card, LfgParticipant participant, Guid userId, decimal price)
        {
            if (price > 0)
            {
                var wallet = await walletRepo.GetOrCreateWalletForUpdateAsync(userId);
                if (wallet.Balance < price)
                    return $"Số dư ví không đủ (cần {price:N0}đ, hiện có {wallet.Balance:N0}đ).";

                wallet.Balance -= price;
                wallet.FrozenBalance += price;
                context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.FREEZE, Amount = price, Status = HoldStatus, ReferenceId = card.Id });
            }

            participant.PaymentStatus = PaymentStatus.HELD;
            participant.AmountPaid = price;
            participant.SettledAt = null;
            return null;
        }

        /// <summary>
        /// Hoàn tiền cho người chơi. HELD: mở khóa tiền đang giữ về Balance của chính họ (không đụng ví chủ kèo).
        /// RELEASED / PAID (dữ liệu cũ hoặc đã check-in): tiền đã nằm ở ví chủ kèo nên phải trừ lại từ chủ kèo;
        /// allowHostNegative = false thì từ chối nếu ví chủ kèo không đủ.
        /// </summary>
        internal static async Task<(RefundResult? Result, string? Error)> RefundAsync(ApplicationDbContext context, IWalletRepository walletRepo, ILogger logger,
            LfgParticipant participant, LfgCard card, bool allowHostNegative)
        {
            participant.QrCode = null; // vé hết hiệu lực
            if (!participant.UserId.HasValue) return (null, null);
            var amount = participant.AmountPaid;
            var now = DateTimeOffset.UtcNow;

            if (participant.PaymentStatus == PaymentStatus.HELD)
            {
                if (amount > 0)
                {
                    var wallet = await walletRepo.GetOrCreateWalletForUpdateAsync(participant.UserId.Value);
                    if (wallet.FrozenBalance < amount)
                        logger.LogError("Frozen balance of wallet {WalletId} ({Frozen}) is less than held LFG amount {Amount} for card {CardId}", wallet.Id, wallet.FrozenBalance, amount, card.Id);
                    wallet.FrozenBalance = Math.Max(0, wallet.FrozenBalance - amount);
                    wallet.Balance += amount;
                    context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.REFUND, Amount = amount, Status = RefundStatus, ReferenceId = card.Id });
                }
                participant.PaymentStatus = PaymentStatus.REFUNDED;
                participant.SettledAt = now;
                return (new RefundResult(amount, 0m), null);
            }

            if ((participant.PaymentStatus == PaymentStatus.RELEASED || participant.PaymentStatus == PaymentStatus.PAID) && amount > 0)
            {
                var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(new[] { participant.UserId.Value, card.HostId });
                var hostWallet = wallets[card.HostId];
                var userWallet = wallets[participant.UserId.Value];
                if (!allowHostNegative && hostWallet.Balance < amount)
                    return (null, "Tiền của người chơi đã được chuyển cho chủ kèo và ví chủ kèo không đủ số dư để hoàn lại lúc này.");

                hostWallet.Balance -= amount;
                userWallet.Balance += amount;
                context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.PAYOUT, Amount = amount, Status = RefundStatus, ReferenceId = card.Id });
                context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = userWallet.Id, Type = TransactionType.REFUND, Amount = amount, Status = RefundStatus, ReferenceId = card.Id });
                if (hostWallet.Balance < 0)
                    logger.LogWarning("Host wallet {HostId} is negative ({Balance}) after refunding released LFG money for card {CardId}", card.HostId, hostWallet.Balance, card.Id);

                participant.PaymentStatus = PaymentStatus.REFUNDED;
                participant.SettledAt = now;
                return (new RefundResult(amount, amount), null);
            }

            return (null, null);
        }

        /// <summary>
        /// Hoàn một phần tiền của người trả hộ (khi một người được trả hộ rời / bị loại). HELD: mở khóa phần đó trong ví người trả hộ;
        /// RELEASED: tiền đã ở ví chủ kèo nên trừ lại từ chủ kèo. Giảm AmountPaid của người trả hộ tương ứng
        /// </summary>
        internal static async Task<string?> RefundShareAsync(ApplicationDbContext context, IWalletRepository walletRepo, ILogger logger,
            LfgParticipant payer, LfgCard card, decimal amount, bool allowHostNegative)
        {
            if (!payer.UserId.HasValue || amount <= 0) return null;
            amount = Math.Min(amount, payer.AmountPaid);
            if (amount <= 0) return null;

            if (payer.PaymentStatus == PaymentStatus.HELD)
            {
                var wallet = await walletRepo.GetOrCreateWalletForUpdateAsync(payer.UserId.Value);
                if (wallet.FrozenBalance < amount)
                    logger.LogError("Frozen balance of wallet {WalletId} ({Frozen}) is less than LFG share {Amount} for card {CardId}", wallet.Id, wallet.FrozenBalance, amount, card.Id);
                wallet.FrozenBalance = Math.Max(0, wallet.FrozenBalance - amount);
                wallet.Balance += amount;
                context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.REFUND, Amount = amount, Status = RefundStatus, ReferenceId = card.Id });
            }
            else if (payer.PaymentStatus == PaymentStatus.RELEASED || payer.PaymentStatus == PaymentStatus.PAID)
            {
                var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(new[] { payer.UserId.Value, card.HostId });
                var hostWallet = wallets[card.HostId];
                if (!allowHostNegative && hostWallet.Balance < amount)
                    return "Tiền đã được chuyển cho chủ kèo và ví chủ kèo không đủ số dư để hoàn lại lúc này.";
                hostWallet.Balance -= amount;
                wallets[payer.UserId.Value].Balance += amount;
                context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.PAYOUT, Amount = amount, Status = RefundStatus, ReferenceId = card.Id });
                context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = wallets[payer.UserId.Value].Id, Type = TransactionType.REFUND, Amount = amount, Status = RefundStatus, ReferenceId = card.Id });
            }
            else return null;

            payer.AmountPaid -= amount;
            return null;
        }

        /// <summary>Chuyển tiền đang tạm giữ của người chơi cho chủ kèo. Trả về false nếu người chơi không ở trạng thái HELD.</summary>
        internal static async Task<bool> ReleaseAsync(ApplicationDbContext context, IWalletRepository walletRepo, ILogger logger, LfgParticipant participant, LfgCard card)
        {
            if (participant.PaymentStatus != PaymentStatus.HELD || !participant.UserId.HasValue) return false;
            var amount = participant.AmountPaid;

            if (amount > 0)
            {
                var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(new[] { participant.UserId.Value, card.HostId });
                var userWallet = wallets[participant.UserId.Value];
                var hostWallet = wallets[card.HostId];
                if (userWallet.FrozenBalance < amount)
                    logger.LogError("Frozen balance of wallet {WalletId} ({Frozen}) is less than held LFG amount {Amount} for card {CardId}", userWallet.Id, userWallet.FrozenBalance, amount, card.Id);

                userWallet.FrozenBalance = Math.Max(0, userWallet.FrozenBalance - amount);
                hostWallet.Balance += amount;
                context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = userWallet.Id, Type = TransactionType.RELEASE, Amount = amount, Status = ReleaseStatus, ReferenceId = card.Id });
                context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.DEPOSIT, Amount = amount, Status = ReleaseStatus, ReferenceId = card.Id });
            }

            participant.PaymentStatus = PaymentStatus.RELEASED;
            participant.SettledAt = DateTimeOffset.UtcNow;
            return true;
        }
    }
}
