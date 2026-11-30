using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Mốc chốt kèo LFG: mặc định 48 giờ trước giờ chơi (một mốc duy nhất), đổi được bằng cấu hình Lfg:LockMinutes.
    /// Kèo phải được tạo trước mốc này.
    /// - Trước mốc: kèo đang gom người. Chưa đủ người (và trả đủ tiền) tới mốc này thì hệ thống tự hủy: người tham gia được hoàn 100%,
    ///   chủ kèo chỉ được hoàn 50% tiền sân (50% còn lại là phí giữ sân cho chủ sân). Hệ thống nhắc chủ kèo trước mốc 6 giờ;
    ///   chủ kèo có thể chốt sớm và tự gánh suất trống (confirm-absorb) để kèo không bị hủy.
    ///   Người chơi tự hủy suất được hoàn theo bậc thang như hủy đơn đặt sân (từ 7 ngày 100%, từ 3 ngày 80%, từ 48 giờ 50%),
    ///   phần không hoàn chuyển cho chủ kèo.
    /// - Từ mốc trở đi: kèo đã chốt.
    ///   Người chơi hủy suất (bùng kèo): tiền đang giữ của họ chuyển thẳng vào số dư của chủ kèo để đền bù, bị trừ 10 điểm Fair Play.
    /// - Chủ kèo hủy kèo (bất kỳ lúc nào trước giờ chơi): người tham gia được hoàn 100% và nhận mã giảm 5% (đặt 1 ca lẻ);
    ///   tiền sân của chủ kèo hoàn theo bậc thang (từ 7 ngày 100%, từ 3 ngày 80%, từ 48 giờ 50%, dưới 48 giờ 0%), phần còn lại
    ///   chuyển cho chủ sân; chủ kèo bị trừ 10 điểm Fair Play.
    /// </summary>
    public static class LfgRules
    {
        public const int DefaultLockMinutes = 48 * 60;

        /// <summary>Số phút trước giờ chơi kèo được chốt (Lfg:LockMinutes, mặc định 48 giờ). Đọc 1 lần lúc khởi động</summary>
        public static int LockMinutes { get; private set; } = DefaultLockMinutes;
        public static TimeSpan LockBefore => TimeSpan.FromMinutes(LockMinutes);

        /// <summary>Mốc chốt dạng chữ để ghi trong thông báo, vd "48 giờ", "10 phút"</summary>
        public static string LockLabel => LockMinutes % 60 == 0 ? $"{LockMinutes / 60} giờ" : $"{LockMinutes} phút";

        /// <summary>Đặt mốc chốt từ cấu hình; giá trị không hợp lệ (không phải số, âm) thì giữ mặc định 48 giờ</summary>
        public static void Configure(string? lockMinutes)
        {
            LockMinutes = int.TryParse(lockMinutes, out var m) && m >= 0 ? m : DefaultLockMinutes;
        }

        /// <summary>Kèo đã chốt (đã qua mốc chốt trước giờ chơi)</summary>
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
