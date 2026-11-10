using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Mốc thời gian của kèo LFG:
    /// - Trước 48 giờ so với giờ chơi: kèo đang gom người. Chưa đủ người (và trả đủ tiền) tới mốc này thì hệ thống tự hủy, hoàn 100%.
    ///   Người chơi tự hủy suất trong giai đoạn này được hoàn 100%.
    /// - Từ mốc 48 giờ: kèo đã chốt; người chơi hủy suất không được hoàn tiền.
    /// - Chủ kèo tự hủy được tới trước giờ chơi 24 giờ, không cần bỏ phiếu (hoàn 100% cho mọi người, chủ kèo bị trừ điểm Fair Play).
    /// - Trong vòng 24 giờ trước giờ chơi: chủ kèo muốn hủy phải gửi yêu cầu để mọi người bỏ phiếu; hủy (chủ kèo hoặc người chơi)
    ///   bị trừ 10 điểm Fair Play và không ai được hoàn tiền.
    /// </summary>
    public static class LfgRules
    {
        public static readonly TimeSpan LockBefore = TimeSpan.FromHours(48);
        public static readonly TimeSpan LateCancelBefore = TimeSpan.FromHours(24);
        /// <summary>Chủ kèo tự hủy kèo được tới mốc này (trước giờ chơi), sau đó phải bỏ phiếu</summary>
        public static readonly TimeSpan HostCancelBefore = LateCancelBefore;

        /// <summary>Kèo đã chốt (đã qua mốc 48 giờ trước giờ chơi)</summary>
        public static bool IsLocked(DateTimeOffset startTime, DateTimeOffset now) => now >= startTime - LockBefore;

        /// <summary>Đang trong 24 giờ cuối trước giờ chơi</summary>
        public static bool IsLateCancel(DateTimeOffset startTime, DateTimeOffset now) => now >= startTime - LateCancelBefore;

        /// <summary>Kèo đối kháng: người đi cùng nhóm do người khác mời thì người mời là người đại diện chịu điểm Fair Play</summary>
        public static Guid Representative(int? sideSize, Guid userId, Guid? invitedById) =>
            sideSize.HasValue && invitedById.HasValue ? invitedById.Value : userId;

        /// <summary>Lý do hủy có sẵn (người dùng chọn hoặc tự nhập)</summary>
        public static readonly IReadOnlyList<string> CancelReasons = new[]
        {
            "Bận việc đột xuất",
            "Sức khỏe / chấn thương",
            "Thời tiết xấu",
            "Sân có sự cố",
            "Không đủ người chơi",
            "Lý do khác"
        };

        /// <summary>Lý do hủy: bắt buộc, tối đa 500 ký tự</summary>
        public static string? ValidateReason(string? reason)
        {
            if (string.IsNullOrWhiteSpace(reason)) return "Vui lòng chọn hoặc nhập lý do hủy.";
            return reason.Trim().Length > 500 ? "Lý do hủy tối đa 500 ký tự." : null;
        }
    }
}
