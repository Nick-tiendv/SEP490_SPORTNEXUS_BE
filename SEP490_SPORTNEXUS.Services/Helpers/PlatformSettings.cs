using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using System;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Cấu hình nền tảng lưu trong bảng SystemSettings (Admin chỉnh trên giao diện)</summary>
    public static class PlatformSettings
    {
        public const string BookingFeePercentKey = "BookingFeePercent";
        public const decimal DefaultBookingFeePercent = 5m;

        /// <summary>% hoa hồng nền tảng trên đơn đặt sân: DB, nếu chưa có thì Wallet:BookingFeePercent, mặc định 5%</summary>
        public static async Task<decimal> GetBookingFeePercentAsync(ApplicationDbContext context, IConfiguration configuration)
        {
            var value = await context.SystemSettings.AsNoTracking().Where(s => s.Key == BookingFeePercentKey).Select(s => s.Value).FirstOrDefaultAsync();
            if (TryParse(value, out var db)) return db;
            if (TryParse(configuration["Wallet:BookingFeePercent"], out var cfg)) return cfg;
            return DefaultBookingFeePercent;
        }

        public static async Task SetAsync(ApplicationDbContext context, string key, string value, Guid updatedById)
        {
            var setting = await context.SystemSettings.FirstOrDefaultAsync(s => s.Key == key);
            if (setting == null)
            {
                setting = new SystemSetting { Key = key };
                context.SystemSettings.Add(setting);
            }
            setting.Value = value;
            setting.UpdatedAt = DateTimeOffset.UtcNow;
            setting.UpdatedById = updatedById;
            await context.SaveChangesAsync();
        }

        public const string CheckInOpenBeforeKey = "CheckInOpenBeforeMinutes";
        public const int DefaultCheckInOpenBeforeMinutes = 30;
        public const int MaxCheckInOpenBeforeMinutes = 180;

        /// <summary>Mở check-in trước giờ chơi bao nhiêu phút (Admin chỉnh; mặc định 30, 0 = chỉ từ đúng giờ chơi)</summary>
        public static async Task<int> GetCheckInOpenBeforeMinutesAsync(ApplicationDbContext context)
        {
            var value = await context.SystemSettings.AsNoTracking().Where(s => s.Key == CheckInOpenBeforeKey).Select(s => s.Value).FirstOrDefaultAsync();
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) && m >= 0 && m <= MaxCheckInOpenBeforeMinutes
                ? m : DefaultCheckInOpenBeforeMinutes;
        }

        // % voucher hệ thống tự tặng (Admin chỉnh; mặc định lấy theo hằng số trong VoucherService)
        public const string OwnerCancelVoucherPercentKey = "OwnerCancelVoucherPercent";
        public const string ForceMajeureVoucherPercentKey = "ForceMajeureVoucherPercent";
        public const string LfgHostCancelVoucherPercentKey = "LfgHostCancelVoucherPercent";

        /// <summary>% voucher tự động theo key (1 - 100); chưa cấu hình hoặc sai thì dùng mặc định</summary>
        public static async Task<int> GetVoucherPercentAsync(ApplicationDbContext context, string key, int defaultPercent)
        {
            var value = await context.SystemSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync();
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) && p >= 1 && p <= 100
                ? p : defaultPercent;
        }

        public const double DefaultBookingComplaintHours = 24;

        /// <summary>
        /// Hạn khiếu nại đơn đặt sân sau khi hết ca (Wallet:BookingSettlementHoldHours, mặc định 24 giờ).
        /// Tiền đơn chỉ chuyển cho chủ sân sau hạn này, nên khiếu nại không phải trừ lại ví chủ sân
        /// </summary>
        public static TimeSpan BookingComplaintWindow(IConfiguration configuration) =>
            TimeSpan.FromHours(double.TryParse(configuration["Wallet:BookingSettlementHoldHours"], NumberStyles.Number, CultureInfo.InvariantCulture, out var h) && h >= 0
                ? h : DefaultBookingComplaintHours);

        private static bool TryParse(string? value, out decimal percent) =>
            decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out percent) && percent >= 0 && percent <= 100;
    }
}
