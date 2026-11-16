using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Mốc chốt kèo LFG: 48 giờ trước giờ chơi (một mốc duy nhất).
    /// - Trước mốc: kèo đang gom người. Chưa đủ người (và trả đủ tiền) tới mốc này thì hệ thống tự hủy, hoàn 100%.
    ///   Người chơi tự hủy suất được hoàn 100%; chủ kèo tự hủy kèo được (hoàn 100% cho mọi người, chủ kèo bị trừ 10 điểm Fair Play).
    /// - Từ mốc trở đi: kèo đã chốt.
    ///   Người chơi hủy suất (bùng kèo): tiền đang giữ của họ chuyển thẳng vào số dư của chủ kèo để đền bù, bị trừ 10 điểm Fair Play.
    ///   Chủ kèo hủy kèo: người tham gia được hoàn 100% và nhận thêm phần bồi thường = 50% tiền sân chia đều (trừ vào phần hoàn
    ///   tiền sân của chủ kèo), chủ kèo bị trừ 20 điểm Fair Play.
    /// </summary>
    public static class LfgRules
    {
        /// <summary>Số giờ trước giờ chơi kèo được chốt. Hằng số để dùng được trong biểu thức truy vấn EF</summary>
        public const int LockHours = 48;
        public static readonly TimeSpan LockBefore = TimeSpan.FromHours(LockHours);

        /// <summary>Kèo đã chốt (đã qua mốc 48 giờ trước giờ chơi)</summary>
        public static bool IsLocked(DateTimeOffset startTime, DateTimeOffset now) => now >= startTime - LockBefore;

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
