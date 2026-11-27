using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using System;
using System.Linq;
using System.Threading.Tasks;
using SEP490_SPORTNEXUS_BE.Services.Helpers;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Tạm giữ tiền LFG (escrow) bằng Wallet.FrozenBalance:
    /// - Vào kèo: Balance người chơi -> FrozenBalance người chơi (HELD), chủ kèo chưa nhận gì.
    /// - Rời / bị loại / kèo bị hủy: FrozenBalance -> Balance người chơi (REFUNDED), không phụ thuộc ví chủ kèo.
    /// - Rời kèo đã chốt (bùng kèo): FrozenBalance người chơi -> Balance chủ kèo ngay lập tức để đền bù (ForfeitToHostAsync).
    /// - Check-in hoặc quá giờ chơi (RELEASED): tiền người chơi KHÔNG chuyển cho chủ kèo. Phần đó gắn vào đơn sân của kèo
    ///   thành 1 dòng góp tiền của chính người chơi (vẫn nằm trong FrozenBalance của họ), chủ kèo được hoàn đúng số đó
    ///   từ phần tiền sân đã trả trước. Hết ca + hạn khiếu nại, đơn sân chuyển toàn bộ cho chủ sân: không có tiền đi giữa người chơi.
    /// Mọi thao tác khóa ví (SELECT ... FOR UPDATE) và không tự mở transaction: phải gọi bên trong transaction
    /// của luồng gọi, sau khi đã khóa dòng kèo, rồi luồng gọi SaveChanges + commit.
    /// </summary>
    internal static class LfgEscrowHelper
    {
        internal const string HoldStatus = "LFG_HOLD";
        internal const string RefundStatus = "LFG_REFUND";
        internal const string ReleaseStatus = "LFG_RELEASE";
        /// <summary>Chủ kèo được hoàn phần tiền sân mà người chơi đã góp thay (REFUND), hoặc bị giữ lại khi đảo ngược (FREEZE)</summary>
        internal const string ShareRefundStatus = "LFG_SHARE_REFUND";
        internal const string ShareReholdStatus = "LFG_SHARE_REHOLD";
        /// <summary>Người chơi hủy suất kèo đã chốt: tiền đang giữ chuyển cho chủ kèo để đền bù</summary>
        internal const string ForfeitStatus = "LFG_FORFEIT";

        internal record RefundResult(decimal Amount, decimal ChargedFromHost);

        /// <summary>Tạm giữ PricePerPerson trong ví người chơi; trả về thông báo lỗi nếu không đủ số dư</summary>
        internal static Task<InsufficientBalance?> HoldAsync(ApplicationDbContext context, IWalletRepository walletRepo, LfgCard card, LfgParticipant participant, Guid userId)
            => HoldAmountAsync(context, walletRepo, card, participant, userId, card.PricePerPerson);

        /// <summary>Tạm giữ một số tiền bất kỳ (vd phần của mình + phần trả hộ bạn bè) trong ví người chơi</summary>
        internal static async Task<InsufficientBalance?> HoldAmountAsync(ApplicationDbContext context, IWalletRepository walletRepo, LfgCard card, LfgParticipant participant, Guid userId, decimal price)
        {
            if (price > 0)
            {
                var wallet = await walletRepo.GetOrCreateWalletForUpdateAsync(userId);
                if (wallet.Balance < price)
                    return new InsufficientBalance(price, wallet.Balance);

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
                // Phần tiền đã gắn vào đơn sân chưa chốt: đảo ngược trong đơn (chủ kèo giữ lại phần đã được hoàn)
                var (unwound, unwindError) = await UnwindBookingShareAsync(context, walletRepo, logger, participant.UserId.Value, card, amount, allowHostNegative);
                if (unwindError != null) return (null, unwindError);
                if (unwound)
                {
                    participant.PaymentStatus = PaymentStatus.REFUNDED;
                    participant.SettledAt = now;
                    return (new RefundResult(amount, amount), null);
                }

                // Dữ liệu cũ (tiền đã nằm ở ví chủ kèo) hoặc đơn sân đã chốt: trừ lại từ ví chủ kèo như trước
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
                var (unwound, unwindError) = await UnwindBookingShareAsync(context, walletRepo, logger, payer.UserId.Value, card, amount, allowHostNegative);
                if (unwindError != null) return unwindError;
                if (unwound)
                {
                    payer.AmountPaid -= amount;
                    return null;
                }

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

        /// <summary>
        /// Người chơi đã có mặt / kèo đã qua giờ: gắn tiền đang giữ của người chơi vào đơn sân của kèo (người chơi thành
        /// 1 người góp tiền của đơn, tiền vẫn trong FrozenBalance của họ) và hoàn cho chủ kèo đúng số đó từ phần tiền sân đã trả.
        /// Đơn sân không còn phần của chủ kèo đang giữ (đã chốt / bị hủy): chuyển cho chủ kèo như trước và ghi log.
        /// Trả về false nếu người chơi không ở trạng thái HELD.
        /// </summary>
        internal static async Task<bool> ReleaseAsync(ApplicationDbContext context, IWalletRepository walletRepo, ILogger logger, LfgParticipant participant, LfgCard card)
        {
            if (participant.PaymentStatus != PaymentStatus.HELD || !participant.UserId.HasValue) return false;
            var amount = participant.AmountPaid;
            var userId = participant.UserId.Value;

            if (amount > 0)
            {
                await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {card.BookingId} FOR UPDATE");
                var hostShare = await HeldShareAsync(context, card.BookingId, card.HostId);
                var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(new[] { userId, card.HostId });
                var userWallet = wallets[userId];
                var hostWallet = wallets[card.HostId];

                if (hostShare != null && hostShare.AmountContributed >= amount)
                {
                    var userShare = await HeldShareAsync(context, card.BookingId, userId);
                    if (userShare != null) userShare.AmountContributed += amount;
                    else context.BookingParticipants.Add(new BookingParticipant
                    {
                        // Không cấp vé đơn: người chơi vào sân bằng vé kèo LFG
                        Id = Guid.NewGuid(), BookingId = card.BookingId, UserId = userId, AmountContributed = amount, PaymentStatus = PaymentStatus.HELD
                    });

                    hostShare.AmountContributed -= amount;
                    hostWallet.FrozenBalance = Math.Max(0, hostWallet.FrozenBalance - amount);
                    hostWallet.Balance += amount;
                    context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.REFUND, Amount = amount, Status = ShareRefundStatus, ReferenceId = card.Id });
                }
                else
                {
                    logger.LogWarning("LFG card {CardId}: booking {BookingId} has no held host share, paying {Amount} to the host directly", card.Id, card.BookingId, amount);
                    if (userWallet.FrozenBalance < amount)
                        logger.LogError("Frozen balance of wallet {WalletId} ({Frozen}) is less than held LFG amount {Amount} for card {CardId}", userWallet.Id, userWallet.FrozenBalance, amount, card.Id);
                    userWallet.FrozenBalance = Math.Max(0, userWallet.FrozenBalance - amount);
                    hostWallet.Balance += amount;
                    context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = userWallet.Id, Type = TransactionType.RELEASE, Amount = amount, Status = ReleaseStatus, ReferenceId = card.Id });
                    context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.DEPOSIT, Amount = amount, Status = ReleaseStatus, ReferenceId = card.Id });
                }
            }

            participant.PaymentStatus = PaymentStatus.RELEASED;
            participant.SettledAt = DateTimeOffset.UtcNow;
            return true;
        }

        /// <summary>
        /// Người chơi hủy suất kèo đã chốt (bùng kèo): chuyển thẳng "amount" đang giữ trong FrozenBalance của người trả tiền
        /// (chính người rời, hoặc người đã trả hộ họ) vào Balance của chủ kèo để đền bù. Không qua đơn sân: tiền sân chủ kèo đã trả
        /// vẫn nguyên trong đơn. Giảm AmountPaid tương ứng; hết tiền giữ thì suất thành RELEASED.
        /// Trả về số tiền đã chuyển (0 nếu suất không còn ở trạng thái HELD, vd đã check-in).
        /// </summary>
        internal static async Task<decimal> ForfeitToHostAsync(ApplicationDbContext context, IWalletRepository walletRepo, ILogger logger,
            LfgParticipant payer, LfgCard card, decimal amount)
        {
            if (payer.PaymentStatus != PaymentStatus.HELD || !payer.UserId.HasValue) return 0;
            amount = Math.Min(amount, payer.AmountPaid);

            if (amount > 0)
            {
                var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(new[] { payer.UserId.Value, card.HostId });
                var payerWallet = wallets[payer.UserId.Value];
                var hostWallet = wallets[card.HostId];
                if (payerWallet.FrozenBalance < amount)
                    logger.LogError("Frozen balance of wallet {WalletId} ({Frozen}) is less than forfeited LFG amount {Amount} for card {CardId}", payerWallet.Id, payerWallet.FrozenBalance, amount, card.Id);
                payerWallet.FrozenBalance = Math.Max(0, payerWallet.FrozenBalance - amount);
                hostWallet.Balance += amount;
                context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = payerWallet.Id, Type = TransactionType.RELEASE, Amount = amount, Status = ForfeitStatus, ReferenceId = card.Id });
                context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.DEPOSIT, Amount = amount, Status = ForfeitStatus, ReferenceId = card.Id });
                payer.AmountPaid -= amount;
            }

            if (payer.AmountPaid <= 0)
            {
                payer.PaymentStatus = PaymentStatus.RELEASED;
                payer.SettledAt = DateTimeOffset.UtcNow;
            }
            return amount;
        }

        /// <summary>
        /// Đảo ngược ReleaseAsync khi phải hoàn "amount" cho người chơi mà phần đó còn nằm trong đơn sân chưa chốt:
        /// mở khóa cho người chơi, chủ kèo giữ lại đúng số đó như lúc trả trước. Unwound = false nếu phần đó không còn trong đơn
        /// </summary>
        private static async Task<(bool Unwound, string? Error)> UnwindBookingShareAsync(ApplicationDbContext context, IWalletRepository walletRepo, ILogger logger,
            Guid userId, LfgCard card, decimal amount, bool allowHostNegative)
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {card.BookingId} FOR UPDATE");
            var userShare = await HeldShareAsync(context, card.BookingId, userId);
            var hostShare = await HeldShareAsync(context, card.BookingId, card.HostId);
            if (userShare == null || hostShare == null || userShare.AmountContributed < amount) return (false, null);

            var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(new[] { userId, card.HostId });
            var userWallet = wallets[userId];
            var hostWallet = wallets[card.HostId];
            if (!allowHostNegative && hostWallet.Balance < amount)
                return (false, "Phần tiền này đã được hoàn cho chủ kèo và ví chủ kèo không đủ số dư để hoàn lại lúc này.");

            userShare.AmountContributed -= amount;
            if (userShare.AmountContributed == 0) userShare.PaymentStatus = PaymentStatus.REFUNDED;
            if (userWallet.FrozenBalance < amount)
                logger.LogError("Frozen balance of wallet {WalletId} ({Frozen}) is less than LFG booking share {Amount} for card {CardId}", userWallet.Id, userWallet.FrozenBalance, amount, card.Id);
            userWallet.FrozenBalance = Math.Max(0, userWallet.FrozenBalance - amount);
            userWallet.Balance += amount;
            context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = userWallet.Id, Type = TransactionType.REFUND, Amount = amount, Status = RefundStatus, ReferenceId = card.Id });

            hostShare.AmountContributed += amount;
            hostWallet.Balance -= amount;
            hostWallet.FrozenBalance += amount;
            context.Transactions.Add(new Transaction { Id = Guid.NewGuid(), WalletId = hostWallet.Id, Type = TransactionType.FREEZE, Amount = amount, Status = ShareReholdStatus, ReferenceId = card.Id });
            if (hostWallet.Balance < 0)
                logger.LogWarning("Host wallet {HostId} is negative ({Balance}) after re-holding LFG share for card {CardId}", card.HostId, hostWallet.Balance, card.Id);
            return (true, null);
        }

        /// <summary>Dòng góp tiền đang giữ của 1 người trong đơn sân (vừa thêm trong context hoặc đã có trong DB)</summary>
        private static async Task<BookingParticipant?> HeldShareAsync(ApplicationDbContext context, Guid bookingId, Guid userId) =>
            context.BookingParticipants.Local.FirstOrDefault(p => p.BookingId == bookingId && p.UserId == userId && !p.IsDeleted && p.PaymentStatus == PaymentStatus.HELD)
            ?? await context.BookingParticipants.FirstOrDefaultAsync(p => p.BookingId == bookingId && p.UserId == userId && !p.IsDeleted && p.PaymentStatus == PaymentStatus.HELD);
    }
}
