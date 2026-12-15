using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Phụ phí chơi lố giờ (Admin cấu hình): lố không quá số phút miễn phí thì 0đ; quá thì phần vượt (trừ phút miễn phí) làm tròn lên
    /// theo block, nhân đơn giá ca sân chia theo phút, làm tròn lên nghìn đồng. Thu tại quầy, hệ thống chỉ ghi nhận
    /// </summary>
    public static class BookingOvertime
    {
        public const string SourceQr = "QR";
        public const string SourceOwner = "OWNER";

        public static int GraceMinutes => RuntimeSettings.Int(SettingKeys.OvertimeGraceMinutes);
        public static int BlockMinutes => RuntimeSettings.Int(SettingKeys.OvertimeBlockMinutes);
        /// <summary>Sau giờ hết ca còn quét QR check-out được trong khoảng này</summary>
        public static TimeSpan QrWindow => RuntimeSettings.Minutes(SettingKeys.OvertimeQrWindowMinutes);
        /// <summary>Sau giờ hết ca chủ sân còn ghi nhận giờ ra thủ công trong khoảng này</summary>
        public static TimeSpan OwnerRecordWindow => RuntimeSettings.Hours(SettingKeys.OvertimeOwnerRecordHours);

        /// <summary>Số phút lố (tròn xuống), số phút tính phí và phụ phí của ca [slotStart, slotEnd] giá slotPrice khi khách rời sân lúc actualEnd</summary>
        public static (int Minutes, int BillableMinutes, decimal Fee) Calculate(DateTimeOffset slotStart, DateTimeOffset slotEnd, decimal slotPrice, DateTimeOffset actualEnd)
        {
            int minutes = actualEnd <= slotEnd ? 0 : (int)Math.Floor((actualEnd - slotEnd).TotalMinutes);
            int grace = GraceMinutes, block = Math.Max(1, BlockMinutes);
            if (minutes <= grace) return (minutes, 0, 0m);
            int billable = (int)Math.Ceiling((minutes - grace) / (double)block) * block;
            var slotMinutes = (decimal)(slotEnd - slotStart).TotalMinutes;
            if (slotMinutes <= 0 || slotPrice <= 0) return (minutes, billable, 0m);
            // Nhân trước chia sau để không lệch số lẻ (100.000đ / 60 phút x 30 phút = đúng 50.000đ)
            var fee = Math.Ceiling(slotPrice * billable / slotMinutes / 1000m) * 1000m;
            return (minutes, billable, fee);
        }

        /// <summary>Câu mô tả kết quả, vd "lố 27 phút: miễn 10 phút đầu, tính 30 phút, phụ phí 50.000đ thu tại quầy"</summary>
        public static string Describe(int minutes, int billable, decimal fee) =>
            minutes <= 0 ? "không chơi lố"
            : fee <= 0 && billable <= 0 ? $"lố {minutes} phút, trong {GraceMinutes} phút miễn phí"
            : $"lố {minutes} phút: miễn {GraceMinutes} phút đầu, tính {billable} phút (làm tròn theo block {BlockMinutes} phút), phụ phí {fee:N0}đ thu tại quầy";
    }
}
