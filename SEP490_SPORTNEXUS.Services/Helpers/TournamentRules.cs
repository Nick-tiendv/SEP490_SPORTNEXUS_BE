using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Mốc thời gian của giải đấu, đổi được bằng cấu hình Tournament:* (đọc 1 lần lúc khởi động, giống Lfg:LockMinutes):
    /// - RegistrationLeadMinutes (mặc định 48 giờ): không nhập hạn đăng ký thì hạn = giờ bắt đầu − mốc này.
    ///   Giải chờ duyệt quá hạn đăng ký thì tự bị từ chối. Ca sớm nhất được chọn khi gửi form giải = lúc gửi + hạn duyệt + nhận đăng ký tối thiểu + mốc này.
    /// - DecisionWindowMinutes (mặc định 24 giờ): hết hạn đăng ký mà thiếu người thì Ban tổ chức có ngần này thời gian
    ///   để hủy / gia hạn / vẫn thi đấu; quá hạn thì tự hủy, hoàn 100% lệ phí.
    /// - ApprovalWindowMinutes (mặc định 24 giờ): Admin phải duyệt trong ngần này kể từ lúc gửi form.
    /// - MinRegistrationOpenMinutes (mặc định 24 giờ): thời gian nhận đăng ký tối thiểu, tính vào ca sớm nhất được chọn.
    /// - CheckInOpenBeforeMinutes (mặc định 45 phút): mở điểm danh trận từ ngần này trước giờ trận.
    /// - MatchNoShowWaitMinutes (mặc định 15 phút): quá giờ trận ngần này mà chỉ 1 bên điểm danh thì bên vắng bị xử thua.
    /// - MatchRemindBeforeMinutes (mặc định 60 phút): nhắc người thi đấu mở mã QR khi còn ngần này tới giờ trận.
    /// - MatchComplaintMinutes (mặc định 15 phút): hạn khiếu nại kết quả trận khi giải không đặt riêng.
    /// - MinRestBetweenMatchesMinutes (mặc định 20 phút): nghỉ tối thiểu giữa 2 trận của cùng đấu thủ khi xếp lịch.
    /// </summary>
    public static class TournamentRules
    {
        public const int DefaultRegistrationLeadMinutes = 48 * 60;
        public const int DefaultDecisionWindowMinutes = 24 * 60;
        public const int DefaultApprovalWindowMinutes = 24 * 60;
        public const int DefaultMinRegistrationOpenMinutes = 24 * 60;
        public const int DefaultCheckInOpenBeforeMinutes = 45;
        public const int DefaultMatchNoShowWaitMinutes = 15;
        public const int DefaultMatchRemindBeforeMinutes = 60;
        public const int DefaultMatchComplaintMinutes = 15;
        public const int DefaultMinRestBetweenMatchesMinutes = 20;

        public static int RegistrationLeadMinutes { get; private set; } = DefaultRegistrationLeadMinutes;
        public static int DecisionWindowMinutes { get; private set; } = DefaultDecisionWindowMinutes;
        public static int ApprovalWindowMinutes { get; private set; } = DefaultApprovalWindowMinutes;
        public static int MinRegistrationOpenMinutes { get; private set; } = DefaultMinRegistrationOpenMinutes;
        public static int CheckInOpenBeforeMinutes { get; private set; } = DefaultCheckInOpenBeforeMinutes;
        public static int MatchNoShowWaitMinutes { get; private set; } = DefaultMatchNoShowWaitMinutes;
        public static int MatchRemindBeforeMinutes { get; private set; } = DefaultMatchRemindBeforeMinutes;
        public static int MatchComplaintMinutes { get; private set; } = DefaultMatchComplaintMinutes;
        public static int MinRestBetweenMatchesMinutes { get; private set; } = DefaultMinRestBetweenMatchesMinutes;

        public static TimeSpan RegistrationLead => TimeSpan.FromMinutes(RegistrationLeadMinutes);
        public static TimeSpan DecisionWindow => TimeSpan.FromMinutes(DecisionWindowMinutes);
        public static TimeSpan ApprovalWindow => TimeSpan.FromMinutes(ApprovalWindowMinutes);
        public static TimeSpan MinRegistrationOpen => TimeSpan.FromMinutes(MinRegistrationOpenMinutes);
        public static TimeSpan MatchNoShowWait => TimeSpan.FromMinutes(MatchNoShowWaitMinutes);
        public static TimeSpan MatchRemindBefore => TimeSpan.FromMinutes(MatchRemindBeforeMinutes);
        public static TimeSpan MinRestBetweenMatches => TimeSpan.FromMinutes(MinRestBetweenMatchesMinutes);

        /// <summary>Hạn quyết định dạng chữ để ghi trong thông báo, vd "24 giờ", "15 phút"</summary>
        public static string DecisionWindowLabel => Label(DecisionWindowMinutes);

        /// <summary>Đặt các mốc từ cấu hình; <paramref name="get"/> nhận tên mốc (vd "RegistrationLeadMinutes"), giá trị không hợp lệ thì giữ mặc định</summary>
        public static void Configure(Func<string, string?> get)
        {
            RegistrationLeadMinutes = Parse(get("RegistrationLeadMinutes"), DefaultRegistrationLeadMinutes, min: 0);
            DecisionWindowMinutes = Parse(get("DecisionWindowMinutes"), DefaultDecisionWindowMinutes, min: 1);
            ApprovalWindowMinutes = Parse(get("ApprovalWindowMinutes"), DefaultApprovalWindowMinutes, min: 1);
            MinRegistrationOpenMinutes = Parse(get("MinRegistrationOpenMinutes"), DefaultMinRegistrationOpenMinutes, min: 0);
            CheckInOpenBeforeMinutes = Parse(get("CheckInOpenBeforeMinutes"), DefaultCheckInOpenBeforeMinutes, min: 0);
            MatchNoShowWaitMinutes = Parse(get("MatchNoShowWaitMinutes"), DefaultMatchNoShowWaitMinutes, min: 1);
            MatchRemindBeforeMinutes = Parse(get("MatchRemindBeforeMinutes"), DefaultMatchRemindBeforeMinutes, min: 1);
            MatchComplaintMinutes = Parse(get("MatchComplaintMinutes"), DefaultMatchComplaintMinutes, min: 1);
            MinRestBetweenMatchesMinutes = Parse(get("MinRestBetweenMatchesMinutes"), DefaultMinRestBetweenMatchesMinutes, min: 0);
        }

        /// <summary>Số phút từ cấu hình; không phải số hoặc nhỏ hơn <paramref name="min"/> thì lấy <paramref name="fallback"/></summary>
        public static int Parse(string? value, int fallback, int min) =>
            int.TryParse(value, out var m) && m >= min ? m : fallback;

        public static string Label(int minutes) => minutes % 60 == 0 ? $"{minutes / 60} giờ" : $"{minutes} phút";
    }
}
