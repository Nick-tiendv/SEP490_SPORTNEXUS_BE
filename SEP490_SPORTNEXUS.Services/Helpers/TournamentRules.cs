using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Mốc thời gian của giải đấu, đổi được bằng cấu hình (đọc 1 lần lúc khởi động, giống Lfg:LockMinutes):
    /// - Tournament:RegistrationLeadMinutes (mặc định 48 giờ): không nhập hạn đăng ký thì hạn = giờ bắt đầu − mốc này.
    ///   Giải chờ duyệt quá hạn đăng ký thì tự bị từ chối. Ca sớm nhất được chọn khi gửi form giải = lúc gửi + 24h duyệt + 24h nhận đăng ký + mốc này.
    /// - Tournament:DecisionWindowMinutes (mặc định 24 giờ): hết hạn đăng ký mà thiếu người thì Ban tổ chức có ngần này thời gian
    ///   để hủy / gia hạn / vẫn thi đấu; quá hạn thì tự hủy, hoàn 100% lệ phí.
    /// </summary>
    public static class TournamentRules
    {
        public const int DefaultRegistrationLeadMinutes = 48 * 60;
        public const int DefaultDecisionWindowMinutes = 24 * 60;

        public static int RegistrationLeadMinutes { get; private set; } = DefaultRegistrationLeadMinutes;
        public static int DecisionWindowMinutes { get; private set; } = DefaultDecisionWindowMinutes;

        public static TimeSpan RegistrationLead => TimeSpan.FromMinutes(RegistrationLeadMinutes);
        public static TimeSpan DecisionWindow => TimeSpan.FromMinutes(DecisionWindowMinutes);

        /// <summary>Hạn quyết định dạng chữ để ghi trong thông báo, vd "24 giờ", "15 phút"</summary>
        public static string DecisionWindowLabel => Label(DecisionWindowMinutes);

        /// <summary>Đặt các mốc từ cấu hình; giá trị không hợp lệ thì giữ mặc định</summary>
        public static void Configure(string? registrationLeadMinutes, string? decisionWindowMinutes)
        {
            RegistrationLeadMinutes = Parse(registrationLeadMinutes, DefaultRegistrationLeadMinutes, min: 0);
            DecisionWindowMinutes = Parse(decisionWindowMinutes, DefaultDecisionWindowMinutes, min: 1);
        }

        /// <summary>Số phút từ cấu hình; không phải số hoặc nhỏ hơn <paramref name="min"/> thì lấy <paramref name="fallback"/></summary>
        public static int Parse(string? value, int fallback, int min) =>
            int.TryParse(value, out var m) && m >= min ? m : fallback;

        public static string Label(int minutes) => minutes % 60 == 0 ? $"{minutes / 60} giờ" : $"{minutes} phút";
    }
}
