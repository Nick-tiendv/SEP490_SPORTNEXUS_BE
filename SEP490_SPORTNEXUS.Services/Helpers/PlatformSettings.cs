using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Finances;
using System;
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

        private static bool TryParse(string? value, out decimal percent) =>
            decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out percent) && percent >= 0 && percent <= 100;
    }
}
