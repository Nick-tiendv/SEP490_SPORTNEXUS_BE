using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Bookings;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using SEP490_SPORTNEXUS_BE.Services.Helpers;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Tiền đặt sân (escrow) nằm trong FrozenBalance của chính từng người đã trả:
    /// - Trả tiền: Balance -> FrozenBalance (người tham gia ở trạng thái HELD)
    /// - Hết giờ ca (chơi xong): FrozenBalance của từng người -> ví chủ sân (trừ phí hoa hồng nền tảng do Admin cấu hình, mặc định 5% trên giá gốc của ca)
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
        // Trợ giá voucher (TransactionType.SYSTEM_SUBSIDY): Ví Nền Tảng (SystemAccount) bù cho chủ sân phần khách được giảm
        /// <summary>Ví chủ sân nhận tiền bù voucher (+)</summary>
        public const string SubsidyInStatus = "VOUCHER_SUBSIDY";
        /// <summary>Ví Nền Tảng chi tiền bù voucher (-)</summary>
        public const string SubsidyOutStatus = "VOUCHER_SUBSIDY_OUT";
        /// <summary>Ví chủ sân bị trừ lại tiền bù khi khách được trả lại voucher (-)</summary>
        public const string SubsidyClawbackStatus = "VOUCHER_SUBSIDY_CLAWBACK";
        /// <summary>Ví Nền Tảng thu lại tiền bù (+)</summary>
        public const string SubsidyReturnStatus = "VOUCHER_SUBSIDY_RETURN";

        public static bool IsWalkIn(string? dynamicQrCode) =>
            !string.IsNullOrWhiteSpace(dynamicQrCode) && dynamicQrCode.StartsWith("WALKIN|", StringComparison.OrdinalIgnoreCase);

        /// <summary>Tạm giữ tiền của 1 người tham gia trong ví của họ; trả về lỗi nếu không đủ số dư</summary>
        public static async Task<InsufficientBalance?> HoldAsync(ApplicationDbContext context, IWalletRepository walletRepo, BookingParticipant participant)
        {
            var amount = participant.AmountContributed;
            if (amount > 0)
            {
                var wallet = await walletRepo.GetOrCreateWalletForUpdateAsync(participant.UserId);
                if (wallet.Balance < amount)
                    return new InsufficientBalance(amount, wallet.Balance, $"Số dư ví không đủ (cần {amount:N0} Điểm, hiện có {wallet.Balance:N0} Điểm)");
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
        /// (đơn được chốt tiền). Đơn của kèo LFG: người nhận suất (phần đã gắn vào đơn khi check-in) luôn được hoàn đủ, phần thiếu
        /// trừ vào phần hoàn của chủ kèo, không đủ thì chủ sân chịu. Gọi khi hủy đơn / xử lý khiếu nại. Trả về số tiền đã hoàn thực tế.
        /// Voucher của đơn được trả lại cho khách khi đơn được hoàn hết, hoặc khi hủy đơn có hoàn tiền (releaseVoucher = true);
        /// khiếu nại hoàn một phần (releaseVoucher = false) thì khách vẫn dùng voucher và chủ sân giữ tiền bù.
        /// refundPercent: mức hoàn theo chính sách, dùng cho đơn 0đ (voucher 100%) vì không có tiền để so; null = giữ voucher của đơn 0đ
        /// </summary>
        public static async Task<decimal> RefundAsync(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration,
            Booking booking, decimal amount, string refundStatus, bool releaseVoucher = true, decimal? refundPercent = null)
        {
            if (IsWalkIn(booking.DynamicQRCode)) return 0;
            await LoadParticipantsAsync(context, booking);
            return booking.SettledAt == null
                ? await SettleHeldAsync(context, walletRepo, configuration, booking, amount, refundStatus, lfgFull: true, isRefund: true, releaseVoucher: releaseVoucher, refundPercent: refundPercent)
                : await RefundAfterSettlementAsync(context, walletRepo, configuration, booking, amount, refundStatus, releaseVoucher, refundPercent);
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
            Booking booking, decimal refundAmount, string refundStatus, bool lfgFull = false, bool isRefund = false, bool releaseVoucher = false, decimal? refundPercent = null)
        {
            var held = booking.Participants.Where(p => !p.IsDeleted && p.PaymentStatus == PaymentStatus.HELD && p.AmountContributed > 0).ToList();
            decimal paid = held.Sum(p => p.AmountContributed);
            refundAmount = Math.Clamp(refundAmount, 0, paid);
            var refunds = lfgFull
                ? await AllocateAsync(context, booking, held, refundAmount, paid)
                : Split(refundAmount, held.Select(p => p.AmountContributed).ToList());

            var ownerId = await OwnerIdAsync(context, booking.Id);
            var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(WalletIds(booking, held, ownerId));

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
            if (isRefund) await ReleaseVoucherIfReturnedAsync(context, booking, refunds.Sum(), releaseVoucher, refundPercent);
            await SyncOwnerAsync(context, await Helpers.PlatformSettings.GetBookingFeePercentAsync(context, configuration), booking, wallets, ownerId);
            return refunds.Sum();
        }

        private static async Task<decimal> RefundAfterSettlementAsync(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration,
            Booking booking, decimal amount, string refundStatus, bool releaseVoucher, decimal? refundPercent)
        {
            amount = Math.Clamp(amount, 0, booking.PaidAmount - booking.RefundedAmount);
            // Đơn kèo LFG vẫn hoàn đủ cho người nhận suất kể cả khi Admin chọn hoàn 0%
            if (booking.PaidAmount - booking.RefundedAmount <= 0) return 0;

            var payers = booking.Participants.Where(p => !p.IsDeleted && p.AmountContributed > 0
                && (p.PaymentStatus == PaymentStatus.RELEASED || p.PaymentStatus == PaymentStatus.REFUNDED)).ToList();
            if (payers.Count == 0) return 0;
            var refunds = await AllocateAsync(context, booking, payers, amount, booking.PaidAmount - booking.RefundedAmount, settled: true);
            if (refunds.Sum() == 0) return 0;

            var ownerId = await OwnerIdAsync(context, booking.Id);
            var wallets = await walletRepo.GetOrCreateWalletsForUpdateAsync(WalletIds(booking, payers, ownerId));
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
            await ReleaseVoucherIfReturnedAsync(context, booking, refunds.Sum(), releaseVoucher, refundPercent);
            // Chủ sân trả lại phần hoàn (ví có thể âm nếu đã tiêu hết)
            await SyncOwnerAsync(context, await Helpers.PlatformSettings.GetBookingFeePercentAsync(context, configuration), booking, wallets, ownerId);
            return refunds.Sum();
        }

        /// <summary>Ví cần khóa: người đã trả, chủ sân, và Ví Nền Tảng nếu đơn có áp voucher (khóa cùng một lần để giữ thứ tự khóa)</summary>
        private static IEnumerable<Guid> WalletIds(Booking booking, IEnumerable<BookingParticipant> payers, Guid ownerId)
        {
            var ids = payers.Select(p => p.UserId).Append(ownerId);
            return booking.DiscountAmount > 0 ? ids.Append(SystemAccount.Id) : ids;
        }

        /// <summary>
        /// Trả voucher cho khách khi đơn được hoàn hết, hoặc khi hủy đơn có hoàn tiền. Gọi trước SyncOwnerAsync để chủ sân bị trừ lại tiền bù.
        /// Đơn 0đ (voucher 100%) không có tiền để so nên dựa vào mức hoàn theo chính sách (refundPercent)
        /// </summary>
        private static async Task ReleaseVoucherIfReturnedAsync(ApplicationDbContext context, Booking booking, decimal refunded, bool releaseVoucher, decimal? refundPercent)
        {
            if (booking.VoucherId == null) return;
            bool free = booking.PaidAmount <= 0;
            bool fullyRefunded = free ? refundPercent >= 100 : booking.RefundedAmount >= booking.PaidAmount;
            bool refundedSome = free ? refundPercent > 0 : refunded > 0;
            if (fullyRefunded || (releaseVoucher && refundedSome))
                await VoucherService.ReleaseBookingVoucherAsync(context, booking);
        }

        /// <summary>
        /// Tiền chủ sân đáng nhận = (đã trả + tiền bù voucher - đã hoàn) - phí nền tảng; cộng / trừ phần chênh lệch vào ví chủ sân.
        /// Tiền bù voucher (đơn còn giữ voucher) do Ví Nền Tảng chi qua giao dịch SYSTEM_SUBSIDY (đã trừ phí hoa hồng trên phần bù),
        /// phần còn lại lấy từ tiền khách trả. Khách được trả lại voucher thì chủ sân bị trừ lại tiền bù, trả về Ví Nền Tảng
        /// </summary>
        private static async Task SyncOwnerAsync(ApplicationDbContext context, decimal feePercent, Booking booking, Dictionary<Guid, Wallet> wallets, Guid ownerId)
        {
            var ownerWallet = wallets[ownerId];
            // % hoa hồng chốt lần đầu chuyển tiền cho chủ sân; hoàn tiền về sau tính lại theo đúng % đó
            booking.PlatformFeePercent ??= feePercent;
            feePercent = booking.PlatformFeePercent.Value;
            decimal subsidy = booking.VoucherId != null ? booking.DiscountAmount : 0m;
            decimal gross = Math.Max(0, booking.PaidAmount + subsidy - booking.RefundedAmount);
            decimal fee = gross > 0 ? Math.Min(gross, FeeOf(booking, feePercent)) : 0m;
            decimal delta = gross - fee - booking.OwnerEarning;
            booking.PlatformFee = fee;

            if (booking.DiscountAmount > 0)
            {
                decimal subsidyNet = Math.Min(gross - fee, subsidy - Math.Round(subsidy * feePercent / 100m, 0));
                decimal subsidyDelta = subsidyNet - await SubsidyPaidAsync(context, booking.Id, ownerWallet.Id);
                if (subsidyDelta != 0)
                {
                    TransferSubsidy(context, booking.Id, wallets[SystemAccount.Id], ownerWallet, subsidyDelta);
                    booking.OwnerEarning += subsidyDelta;
                    delta -= subsidyDelta;
                }
            }

            if (delta == 0) return;

            ownerWallet.Balance += delta;

            context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(),
                WalletId = ownerWallet.Id,
                Type = delta > 0 ? TransactionType.DEPOSIT : TransactionType.PAYOUT,
                Amount = Math.Abs(delta),
                Status = delta > 0 ? EarningStatus : ClawbackStatus,
                ReferenceId = booking.Id
            });

            booking.OwnerEarning += delta;
        }

        /// <summary>
        /// Phí nền tảng = % hoa hồng trên giá gốc của ca (trước giảm giá định kỳ / voucher), không phụ thuộc phần chủ sân giữ lại:
        /// hủy đơn mà chủ sân giữ một phần thì nền tảng vẫn thu đủ % trên giá gốc (tối đa bằng phần giữ lại), hoàn hết thì không thu
        /// </summary>
        public static decimal FeeOf(Booking booking, decimal feePercent)
        {
            decimal basePrice = booking.OriginalAmount > 0 ? booking.OriginalAmount : booking.TotalAmount + booking.DiscountAmount;
            return Math.Round(basePrice * feePercent / 100m, 0);
        }

        /// <summary>Chuyển tiền bù voucher: amount > 0 Ví Nền Tảng -> chủ sân, amount < 0 chủ sân -> Ví Nền Tảng. Ví có thể âm</summary>
        private static void TransferSubsidy(ApplicationDbContext context, Guid bookingId, Wallet systemWallet, Wallet ownerWallet, decimal amount)
        {
            bool pay = amount > 0;
            decimal value = Math.Abs(amount);
            systemWallet.Balance -= amount;
            ownerWallet.Balance += amount;
            context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(), WalletId = systemWallet.Id, Type = TransactionType.SYSTEM_SUBSIDY, Amount = value,
                Status = pay ? SubsidyOutStatus : SubsidyReturnStatus, ReferenceId = bookingId
            });
            context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(), WalletId = ownerWallet.Id, Type = TransactionType.SYSTEM_SUBSIDY, Amount = value,
                Status = pay ? SubsidyInStatus : SubsidyClawbackStatus, ReferenceId = bookingId
            });
        }

        /// <summary>Tiền bù voucher chủ sân đang giữ của đơn (đã lưu + chưa lưu trong context)</summary>
        private static async Task<decimal> SubsidyPaidAsync(ApplicationDbContext context, Guid bookingId, Guid ownerWalletId)
        {
            static bool Match(Transaction t, Guid b, Guid w) => t.ReferenceId == b && t.WalletId == w && t.Type == TransactionType.SYSTEM_SUBSIDY;
            decimal saved = await context.Transactions.AsNoTracking()
                .Where(t => t.ReferenceId == bookingId && t.WalletId == ownerWalletId && t.Type == TransactionType.SYSTEM_SUBSIDY)
                .SumAsync(t => t.Status == SubsidyInStatus ? t.Amount : -t.Amount);
            decimal pending = context.ChangeTracker.Entries<Transaction>()
                .Where(e => e.State == EntityState.Added && Match(e.Entity, bookingId, ownerWalletId))
                .Sum(e => e.Entity.Status == SubsidyInStatus ? e.Entity.Amount : -e.Entity.Amount);
            return saved + pending;
        }

        /// <summary>Chia "amount" theo tỷ lệ các phần góp; phần lẻ dồn cho người cuối</summary>
        /// <summary>
        /// Chia tiền hoàn: đơn thường chia theo tỷ lệ góp. Đơn của kèo LFG: người nhận suất được hoàn đủ phần của mình trước
        /// (tổng hoàn tăng lên nếu cần, không quá cap), phần còn lại chia cho chủ kèo / người góp khác
        /// </summary>
        private static async Task<List<decimal>> AllocateAsync(ApplicationDbContext context, Booking booking, List<BookingParticipant> payers, decimal amount, decimal cap, bool settled = false)
        {
            var hostId = await context.LfgCards.AsNoTracking().Where(c => c.BookingId == booking.Id && !c.IsDeleted).Select(c => (Guid?)c.HostId).FirstOrDefaultAsync();
            if (hostId == null) return Split(amount, payers.Select(p => p.AmountContributed).ToList());

            bool IsLfgPlayer(BookingParticipant p) => p.UserId != hostId.Value;
            // Đơn đã chốt và từng được hoàn: người nhận suất chỉ còn được hoàn phần chưa nhận
            var refunded = new Dictionary<Guid, decimal>();
            if (settled)
            {
                var ids = payers.Where(IsLfgPlayer).Select(p => p.UserId).ToList();
                refunded = await context.Transactions.AsNoTracking()
                    .Where(t => t.ReferenceId == booking.Id && t.Type == TransactionType.REFUND && ids.Contains(t.Wallet.UserId))
                    .GroupBy(t => t.Wallet.UserId).Select(g => new { g.Key, Sum = g.Sum(t => t.Amount) })
                    .ToDictionaryAsync(x => x.Key, x => x.Sum);
            }
            decimal Due(BookingParticipant p) => Math.Max(0, p.AmountContributed - refunded.GetValueOrDefault(p.UserId));

            decimal lfgTotal = payers.Where(IsLfgPlayer).Sum(Due);
            amount = Math.Min(Math.Max(amount, lfgTotal), cap);
            var others = payers.Where(p => !IsLfgPlayer(p)).ToList();
            var otherRefunds = Split(Math.Max(0, amount - lfgTotal), others.Select(p => p.AmountContributed).ToList());
            return payers.Select(p => IsLfgPlayer(p) ? Due(p) : otherRefunds[others.IndexOf(p)]).ToList();
        }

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
