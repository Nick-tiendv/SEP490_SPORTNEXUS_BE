using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Tiền đặt sân (escrow) nằm trong FrozenBalance của chính từng người đã trả:
    /// - Trả tiền: Balance -> FrozenBalance (người tham gia ở trạng thái HELD)
    /// - Hết giờ ca (chơi xong): FrozenBalance của từng người -> ví chủ sân (trừ phí nền tảng Wallet:BookingFeePercent)
    /// - Hủy đơn trước khi chơi: phần được hoàn quay về Balance của từng người, phần phí hủy chuyển cho chủ sân
    /// - Hoàn tiền sau khi tiền đã về ví chủ sân (khiếu nại hợp lệ): trừ lại ví chủ sân, cộng cho người đã trả
    /// Mọi hàm khóa ví và không tự mở transaction: gọi trong transaction của luồng gọi rồi SaveChanges + commit.
    /// </summary>
    public static class BookingPayoutHelper
    {
        public const string HoldStatus = "BOOKING_HOLD";
        public const string ReleaseStatus = "BOOKING_RELEASE";
        public const string EarningStatus = "BOOKING_EARNING";
        public const string ClawbackStatus = "BOOKING_CLAWBACK";

        public static decimal FeePercent(IConfiguration configuration) =>
            decimal.TryParse(configuration["Wallet:BookingFeePercent"], NumberStyles.Number, CultureInfo.InvariantCulture, out var p) && p >= 0 && p <= 100 ? p : 0m;

        public static bool IsWalkIn(string? dynamicQrCode) =>
            !string.IsNullOrWhiteSpace(dynamicQrCode) && dynamicQrCode.StartsWith("WALKIN|", StringComparison.OrdinalIgnoreCase);

        /// <summary>Tạm giữ tiền của 1 người tham gia trong ví của họ; trả về lỗi nếu không đủ số dư</summary>
        public static async Task<string?> HoldAsync(ApplicationDbContext context, IWalletRepository walletRepo, BookingParticipant participant)
        {
            var amount = participant.AmountContributed;
            if (amount > 0)
            {
                var wallet = await walletRepo.GetOrCreateWalletForUpdateAsync(participant.UserId);
                if (wallet.Balance < amount)
                    return $"Số dư ví không đủ (cần {amount:N0}đ, hiện có {wallet.Balance:N0}đ)";
                wallet.Balance -= amount;
                wallet.FrozenBalance += amount;
                context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.FREEZE, Amount = amount,
                    Status = HoldStatus, ReferenceId = participant.BookingId
                });
            }
            participant.PaymentStatus = PaymentStatus.HELD;
            return null;
        }

        /// <summary>
        /// Hoàn "amount" cho người đã trả (chia theo tỷ lệ góp). Nếu tiền còn đang giữ thì phần còn lại chuyển luôn cho chủ sân
        /// (đơn được chốt tiền). Gọi khi hủy đơn / xử lý khiếu nại. Trả về số tiền đã hoàn thực tế
        /// </summary>
        public static async Task<decimal> RefundAsync(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration,
            Booking booking, decimal amount, string refundStatus)
        {
            if (IsWalkIn(booking.DynamicQRCode)) return 0;
            await LoadParticipantsAsync(context, booking);
            return booking.SettledAt == null
                ? await SettleHeldAsync(context, walletRepo, configuration, booking, amount, refundStatus)
                : await RefundAfterSettlementAsync(context, walletRepo, configuration, booking, amount, refundStatus);
        }

        /// <summary>Chơi xong: chuyển toàn bộ tiền đang giữ của đơn cho chủ sân</summary>
        public static async Task<decimal> SettleAsync(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration, Booking booking)
        {
            if (IsWalkIn(booking.DynamicQRCode) || booking.SettledAt != null) return 0;
            await LoadParticipantsAsync(context, booking);
            await SettleHeldAsync(context, walletRepo, configuration, booking, 0, "");
            return booking.OwnerEarning;
        }

        private static async Task<decimal> SettleHeldAsync(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration,
            Booking booking, decimal refundAmount, string refundStatus)
        {
            var held = booking.Participants.Where(p => !p.IsDeleted && p.PaymentStatus == PaymentStatus.HELD && p.AmountContributed > 0).ToList();
            decimal paid = held.Sum(p => p.AmountContributed);
            refundAmount = Math.Clamp(refundAmount, 0, paid);
            var refunds = Split(refundAmount, held.Select(p => p.AmountContributed).ToList());

            var ownerId = await OwnerIdAsync(context, booking.Id);
            var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(held.Select(p => p.UserId).Append(ownerId));

            for (int i = 0; i < held.Count; i++)
            {
                var p = held[i];
                var wallet = wallets[p.UserId];
                wallet.FrozenBalance = Math.Max(0, wallet.FrozenBalance - p.AmountContributed);
                decimal refund = refunds[i];
                decimal toOwner = p.AmountContributed - refund;
                if (refund > 0)
                {
                    wallet.Balance += refund;
                    context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.REFUND, Amount = refund,
                        Status = refundStatus, ReferenceId = booking.Id
                    });
                }
                if (toOwner > 0)
                {
                    context.Transactions.Add(new Transaction
                    {
                        Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.RELEASE, Amount = toOwner,
                        Status = ReleaseStatus, ReferenceId = booking.Id
                    });
                }
                p.PaymentStatus = toOwner > 0 ? PaymentStatus.RELEASED : PaymentStatus.REFUNDED;
            }

            booking.PaidAmount = paid;
            booking.RefundedAmount += refunds.Sum();
            booking.SettledAt = DateTimeOffset.UtcNow;
            SyncOwner(context, configuration, booking, wallets[ownerId]);
            return refunds.Sum();
        }

        private static async Task<decimal> RefundAfterSettlementAsync(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration,
            Booking booking, decimal amount, string refundStatus)
        {
            amount = Math.Clamp(amount, 0, booking.PaidAmount - booking.RefundedAmount);
            if (amount == 0) return 0;

            var payers = booking.Participants.Where(p => !p.IsDeleted && p.AmountContributed > 0
                && (p.PaymentStatus == PaymentStatus.RELEASED || p.PaymentStatus == PaymentStatus.REFUNDED)).ToList();
            if (payers.Count == 0) return 0;
            var refunds = Split(amount, payers.Select(p => p.AmountContributed).ToList());

            var ownerId = await OwnerIdAsync(context, booking.Id);
            var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(payers.Select(p => p.UserId).Append(ownerId));
            for (int i = 0; i < payers.Count; i++)
            {
                if (refunds[i] <= 0) continue;
                var wallet = wallets[payers[i].UserId];
                wallet.Balance += refunds[i];
                context.Transactions.Add(new Transaction
                {
                    Id = Guid.NewGuid(), WalletId = wallet.Id, Type = TransactionType.REFUND, Amount = refunds[i],
                    Status = refundStatus, ReferenceId = booking.Id
                });
            }
            booking.RefundedAmount += refunds.Sum();
            // Chủ sân trả lại phần hoàn (ví có thể âm nếu đã tiêu hết)
            SyncOwner(context, configuration, booking, wallets[ownerId]);
            return refunds.Sum();
        }

        /// <summary>Tiền chủ sân đáng nhận = (đã trả - đã hoàn) - phí nền tảng; cộng / trừ phần chênh lệch vào ví chủ sân</summary>
        private static void SyncOwner(ApplicationDbContext context, IConfiguration configuration, Booking booking, Wallet ownerWallet)
        {
            decimal gross = Math.Max(0, booking.PaidAmount - booking.RefundedAmount);
            decimal fee = Math.Round(gross * FeePercent(configuration) / 100m, 0);
            decimal delta = gross - fee - booking.OwnerEarning;
            booking.PlatformFee = fee;
            if (delta == 0) return;

            ownerWallet.Balance += delta;
            context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(), WalletId = ownerWallet.Id,
                Type = delta > 0 ? TransactionType.DEPOSIT : TransactionType.PAYOUT, Amount = Math.Abs(delta),
                Status = delta > 0 ? EarningStatus : ClawbackStatus, ReferenceId = booking.Id
            });
            booking.OwnerEarning += delta;
        }

        /// <summary>Chia "amount" theo tỷ lệ các phần góp; phần lẻ dồn cho người cuối</summary>
        private static List<decimal> Split(decimal amount, List<decimal> weights)
        {
            var result = new List<decimal>();
            decimal total = weights.Sum();
            decimal given = 0;
            for (int i = 0; i < weights.Count; i++)
            {
                decimal part = i == weights.Count - 1 || total == 0 ? amount - given : Math.Round(amount * weights[i] / total, 0);
                part = Math.Clamp(part, 0, Math.Min(weights[i], amount - given));
                result.Add(part);
                given += part;
            }
            return result;
        }

        private static async Task LoadParticipantsAsync(ApplicationDbContext context, Booking booking)
        {
            var entry = context.Entry(booking);
            if (!entry.Collection(b => b.Participants).IsLoaded) await entry.Collection(b => b.Participants).LoadAsync();
        }

        private static Task<Guid> OwnerIdAsync(ApplicationDbContext context, Guid bookingId) =>
            context.Bookings.Where(b => b.Id == bookingId).Select(b => b.CourtSlot.Court.Facility.OwnerId).FirstAsync();
    }
}
