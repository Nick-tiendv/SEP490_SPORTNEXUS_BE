using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using SEP490_SPORTNEXUS_BE.Repositories.Repository;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Implementations
{
    /// <summary>
    /// Tiền đặt sân: khách trả thì nền tảng giữ tạm (escrow), chủ sân nhận tiền khi đơn được "chốt":
    /// - Đơn chơi xong (PAID / CHECKED_IN) và đã qua thời gian giữ: chủ sân nhận toàn bộ tiền đơn
    /// - Đơn bị hủy: chủ sân nhận phần phí hủy không hoàn cho khách
    /// Phí nền tảng (Wallet:BookingFeePercent) trừ trên phần chủ sân nhận.
    /// Hàm đối soát tính lại số tiền chủ sân đáng nhận và cộng / trừ phần chênh lệch vào ví chủ sân,
    /// nên gọi lại sau mỗi lần hủy / hoàn tiền đều đúng (kể cả hoàn tiền sau khi đã trả cho chủ sân).
    /// </summary>
    public static class BookingPayoutHelper
    {
        public const string EarningStatus = "BOOKING_EARNING";
        public const string ClawbackStatus = "BOOKING_CLAWBACK";

        public static decimal FeePercent(IConfiguration configuration) =>
            decimal.TryParse(configuration["Wallet:BookingFeePercent"], NumberStyles.Number, CultureInfo.InvariantCulture, out var p) && p >= 0 && p <= 100 ? p : 0m;

        public static bool IsWalkIn(string? dynamicQrCode) =>
            !string.IsNullOrWhiteSpace(dynamicQrCode) && dynamicQrCode.StartsWith("WALKIN|", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Đối soát tiền chủ sân của 1 đơn. Gọi sau SaveChanges, trong transaction đang mở.
        /// Trả về số tiền vừa cộng (+) / trừ (-) vào ví chủ sân
        /// </summary>
        public static async Task<decimal> SyncOwnerEarningAsync(ApplicationDbContext context, IWalletRepository walletRepo, IConfiguration configuration, Guid bookingId)
        {
            // Khóa đơn để worker chốt tiền và luồng hủy / hoàn tiền không đối soát chồng nhau
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Bookings\" WHERE \"Id\" = {bookingId} FOR UPDATE");

            var booking = await context.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId);
            if (booking == null) return 0;
            await context.Entry(booking).ReloadAsync();

            // Đơn tại quầy: khách trả tiền mặt cho chủ sân, không đi qua ví
            if (IsWalkIn(booking.DynamicQRCode)) return 0;

            var info = await context.Bookings.AsNoTracking()
                .Where(b => b.Id == bookingId)
                .Select(b => new
                {
                    OwnerId = b.CourtSlot.Court.Facility.OwnerId,
                    Penalty = context.BookingCancellations.Where(c => c.BookingId == b.Id && !c.IsDeleted).Select(c => (decimal?)c.PenaltyAmount).FirstOrDefault()
                })
                .FirstAsync();

            decimal gross = booking.Status switch
            {
                BookingStatus.CANCELLED => Math.Max(0, info.Penalty ?? 0),
                BookingStatus.PAID or BookingStatus.CHECKED_IN when booking.SettledAt != null => booking.TotalAmount,
                _ => 0
            };
            decimal fee = Math.Round(gross * FeePercent(configuration) / 100m, 0);
            decimal targetNet = gross - fee;
            decimal delta = targetNet - booking.OwnerEarning;

            booking.PlatformFee = fee;
            if (delta == 0) return 0;

            var ownerWallet = await walletRepo.GetOrCreateWalletForUpdateAsync(info.OwnerId);
            // Hoàn tiền sau khi đã trả cho chủ sân: trừ lại ví chủ sân (có thể âm, chủ sân nợ nền tảng)
            ownerWallet.Balance += delta;
            context.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(),
                WalletId = ownerWallet.Id,
                Type = delta > 0 ? TransactionType.DEPOSIT : TransactionType.PAYOUT,
                Amount = Math.Abs(delta),
                Status = delta > 0 ? EarningStatus : ClawbackStatus,
                ReferenceId = bookingId
            });
            booking.OwnerEarning = targetNet;
            return delta;
        }
    }
}
