using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Chính sách hủy đơn của người đặt (tính theo timeDiff = giờ bắt đầu - hiện tại; gói định kỳ tính theo buổi đầu tiên).
    /// Các mốc và % do Admin cấu hình (RuntimeSettings, nhóm BOOKING_CANCEL), mặc định:
    /// - Từ 7 ngày: hoàn 100%
    /// - Từ 3 ngày đến dưới 7 ngày: hoàn 80%
    /// - Từ 48 giờ đến dưới 3 ngày: hoàn 50%
    /// - Dưới 48 giờ: đơn lẻ hoàn 0%, gói định kỳ không được hủy
    /// Mã bậc (Tier*) giữ nguyên tên cũ để dữ liệu đã lưu không đổi nghĩa
    /// - Đơn chia tiền chưa đủ người góp (PENDING): luôn hoàn 100%
    /// Phần không hoàn chuyển cho chủ sân (trừ phí nền tảng) qua BookingPayoutHelper.RefundAsync
    /// </summary>
    public static class BookingCancelPolicy
    {
        public const string TierFull = "FULL_REFUND_7D";
        public const string TierRefund80 = "REFUND_80_3D";
        public const string TierRefund50 = "REFUND_50_48H";
        public const string TierNoRefund = "NO_REFUND_UNDER_48H";
        public const string TierPackageLocked = "PACKAGE_LOCKED_UNDER_48H";
        public const string TierPendingSplit = "PENDING_SPLIT_FULL_REFUND";

        /// <summary>Hủy ở các bậc này (đơn đã xác nhận, dưới mốc hoàn 100%) được tính là "hủy muộn" khi xét Auto-Ban</summary>
        public static bool IsLateTier(string? tier) => tier == TierRefund80 || tier == TierRefund50 || tier == TierNoRefund;

        public static (bool CanCancel, decimal RefundPercent, string Tier) Evaluate(TimeSpan timeDiff, bool isPackage, bool isPendingSplit)
        {
            if (isPendingSplit && !isPackage) return (true, 100m, TierPendingSplit);
            if (timeDiff >= FullRefundBefore) return (true, 100m, TierFull);
            if (timeDiff >= PartialRefundBefore) return (true, PartialRefundPercent, TierRefund80);
            if (timeDiff >= LateRefundBefore) return (true, LateRefundPercent, TierRefund50);
            return isPackage ? (false, 0m, TierPackageLocked) : (true, 0m, TierNoRefund);
        }

        public static TimeSpan FullRefundBefore => RuntimeSettings.Days(SettingKeys.BookingCancelFullRefundDays);
        public static TimeSpan PartialRefundBefore => RuntimeSettings.Days(SettingKeys.BookingCancelPartialRefundDays);
        public static decimal PartialRefundPercent => RuntimeSettings.Get(SettingKeys.BookingCancelPartialRefundPercent);
        public static TimeSpan LateRefundBefore => RuntimeSettings.Hours(SettingKeys.BookingCancelLateRefundHours);
        public static decimal LateRefundPercent => RuntimeSettings.Get(SettingKeys.BookingCancelLateRefundPercent);

        /// <summary>Bậc thang hoàn tiền dạng chữ, vd "từ 7 ngày 100%, từ 3 ngày 80%, từ 48 giờ 50%, dưới 48 giờ 0%"</summary>
        public static string TiersLabel =>
            $"từ {FullRefundBefore.TotalDays:0} ngày 100%, từ {PartialRefundBefore.TotalDays:0} ngày {PartialRefundPercent:0.##}%, "
            + $"từ {LateRefundBefore.TotalHours:0} giờ {LateRefundPercent:0.##}%, dưới {LateRefundBefore.TotalHours:0} giờ 0%";

        // ---- Auto-Ban hủy liên tục
        public static TimeSpan CountWindow => RuntimeSettings.Days(SettingKeys.BookingBanCountWindowDays);
        public static TimeSpan BanDuration => RuntimeSettings.Days(SettingKeys.BookingBanDays);
        public static TimeSpan RepeatWindow => RuntimeSettings.Days(SettingKeys.BookingBanRepeatWindowDays);
        public static int LateCancelThreshold => RuntimeSettings.Int(SettingKeys.BookingBanLateCancelThreshold);
        public static int AnyCancelThreshold => RuntimeSettings.Int(SettingKeys.BookingBanAnyCancelThreshold);
        public static decimal BanPenalty => -RuntimeSettings.Get(SettingKeys.BookingBanFairPlayPenalty);
    }
}
