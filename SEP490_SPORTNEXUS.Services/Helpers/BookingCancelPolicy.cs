using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Chính sách hủy đơn của người đặt (tính theo timeDiff = giờ bắt đầu - hiện tại; gói định kỳ tính theo buổi đầu tiên):
    /// - Từ 7 ngày: hoàn 100%
    /// - Từ 3 ngày đến dưới 7 ngày: hoàn 80%
    /// - Từ 48 giờ đến dưới 3 ngày: hoàn 50%
    /// - Dưới 48 giờ: đơn lẻ hoàn 0%, gói định kỳ không được hủy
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

        /// <summary>Hủy ở các bậc này (đơn đã xác nhận, dưới 7 ngày) được tính là "hủy muộn" khi xét Auto-Ban</summary>
        public static bool IsLateTier(string? tier) => tier == TierRefund80 || tier == TierRefund50 || tier == TierNoRefund;

        public static (bool CanCancel, decimal RefundPercent, string Tier) Evaluate(TimeSpan timeDiff, bool isPackage, bool isPendingSplit)
        {
            if (isPendingSplit && !isPackage) return (true, 100m, TierPendingSplit);
            if (timeDiff >= TimeSpan.FromDays(7)) return (true, 100m, TierFull);
            if (timeDiff >= TimeSpan.FromDays(3)) return (true, 80m, TierRefund80);
            if (timeDiff >= TimeSpan.FromHours(48)) return (true, 50m, TierRefund50);
            return isPackage ? (false, 0m, TierPackageLocked) : (true, 0m, TierNoRefund);
        }

        // ---- Auto-Ban hủy liên tục
        public static readonly TimeSpan CountWindow = TimeSpan.FromDays(30);
        public static readonly TimeSpan BanDuration = TimeSpan.FromDays(7);
        public static readonly TimeSpan RepeatWindow = TimeSpan.FromDays(90);
        public const int LateCancelThreshold = 3;
        public const int AnyCancelThreshold = 5;
        public const decimal BanPenalty = -15m;
    }
}
