using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using SEP490_SPORTNEXUS_BE.Repositories.Enums;
using System;
using System.Linq.Expressions;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Tạm ngưng cơ sở (Facility.IsSuspended) khi chủ sân không phản hồi khiếu nại BOOKING / FACILITY trong 48 giờ.
    /// Đang tạm ngưng: chặn đặt sân mới, chặn chủ sân rút tiền; chỉ Admin phân xử xong khiếu nại quá hạn mới nhả
    /// </summary>
    public static class FacilitySuspensionRules
    {
        /// <summary>Hạn chủ sân phản hồi khiếu nại (Admin cấu hình, mặc định 48 giờ)</summary>
        public static int OwnerResponseHours => RuntimeSettings.Int(SettingKeys.FacilitySuspensionOwnerResponseHours);

        public static string BookingBlockedMessage =>
            $"Cơ sở này đang tạm ngưng nhận đặt sân do có khiếu nại chưa được chủ sân phản hồi quá {OwnerResponseHours} giờ. Vui lòng chọn cơ sở khác hoặc quay lại sau";
        public static string WithdrawalBlockedMessage =>
            $"Bạn có cơ sở đang bị tạm ngưng do khiếu nại quá {OwnerResponseHours} giờ chưa phản hồi nên chưa thể rút tiền. Vui lòng phản hồi khiếu nại và chờ Admin phân xử";
        public static string CloseReportBlockedMessage =>
            $"Cơ sở đang bị tạm ngưng vì khiếu nại này quá {OwnerResponseHours} giờ chưa được chủ sân phản hồi nên chỉ Admin mới được phân xử, không thể đóng đơn theo cách này";

        /// <summary>
        /// Khiếu nại BOOKING / FACILITY còn mở đã lỡ hạn phản hồi của chủ sân: mở quá 48 giờ mà chủ sân chưa phản hồi,
        /// hoặc phản hồi sau mốc 48 giờ (cơ sở có thể đã bị tạm ngưng trước khi chủ sân phản hồi)
        /// </summary>
        public static Expression<Func<SystemReport, bool>> MissedOwnerDeadline(DateTimeOffset now)
        {
            var cutoff = now.AddHours(-OwnerResponseHours);
            return r => !r.IsDeleted && r.FacilityId != null
                && (r.TargetType == ReportTargetType.BOOKING || r.TargetType == ReportTargetType.FACILITY)
                && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED)
                && r.CreatedAt <= cutoff
                && (r.OwnerRespondedAt == null || r.OwnerRespondedAt > r.CreatedAt.AddHours(OwnerResponseHours));
        }
    }
}

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    public static class ReportDeadlineExtensions
    {
        /// <summary>Gắn hạn phản hồi 48 giờ của chủ sân và cờ đơn vãng lai vào response khiếu nại</summary>
        public static T WithDeadline<T>(this T res, SystemReport r) where T : ResponseModel.ReportSummaryResponse
        {
            bool ownerTarget = r.TargetType is ReportTargetType.BOOKING or ReportTargetType.FACILITY;
            res.OwnerResponseDeadline = ownerTarget ? r.CreatedAt.AddHours(FacilitySuspensionRules.OwnerResponseHours) : null;
            res.IsOwnerResponseOverdue = ownerTarget && r.OwnerRespondedAt == null
                && (r.Status == ReportStatus.PENDING || r.Status == ReportStatus.OWNER_RESPONDED)
                && res.OwnerResponseDeadline <= DateTimeOffset.UtcNow;
            res.IsWalkInBooking = r.Booking != null && Implementations.BookingPayoutHelper.IsWalkIn(r.Booking.DynamicQRCode);
            return res;
        }
    }
}
