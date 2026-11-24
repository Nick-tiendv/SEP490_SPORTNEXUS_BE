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
        public const int OwnerResponseHours = 48;

        public const string BookingBlockedMessage =
            "Cơ sở này đang tạm ngưng nhận đặt sân do có khiếu nại chưa được chủ sân phản hồi quá 48 giờ. Vui lòng chọn cơ sở khác hoặc quay lại sau";
        public const string WithdrawalBlockedMessage =
            "Bạn có cơ sở đang bị tạm ngưng do khiếu nại quá 48 giờ chưa phản hồi nên chưa thể rút tiền. Vui lòng phản hồi khiếu nại và chờ Admin phân xử";
        public const string CloseReportBlockedMessage =
            "Cơ sở đang bị tạm ngưng vì khiếu nại này quá 48 giờ chưa được chủ sân phản hồi nên chỉ Admin mới được phân xử, không thể đóng đơn theo cách này";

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
