using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Mốc thời gian của giải đấu, Admin cấu hình trong SystemSettings (key Tournament*, xem RuntimeSettings);
    /// chưa cấu hình thì lấy appsettings Tournament:*, rồi tới mặc định dưới đây:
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
    /// - ScoreConfirmMinutes (mặc định 5 phút): 1 bên tự báo tỉ số, quá ngần này đối thủ không trả lời thì tự chốt.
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
        public const int DefaultScoreConfirmMinutes = 5;

        public static int RegistrationLeadMinutes => RuntimeSettings.Int(SettingKeys.TournamentRegistrationLeadMinutes);
        public static int DecisionWindowMinutes => RuntimeSettings.Int(SettingKeys.TournamentDecisionWindowMinutes);
        public static int ApprovalWindowMinutes => RuntimeSettings.Int(SettingKeys.TournamentApprovalWindowMinutes);
        public static int MinRegistrationOpenMinutes => RuntimeSettings.Int(SettingKeys.TournamentMinRegistrationOpenMinutes);
        public static int CheckInOpenBeforeMinutes => RuntimeSettings.Int(SettingKeys.TournamentCheckInOpenBeforeMinutes);
        public static int MatchNoShowWaitMinutes => RuntimeSettings.Int(SettingKeys.TournamentMatchNoShowWaitMinutes);
        public static int MatchRemindBeforeMinutes => RuntimeSettings.Int(SettingKeys.TournamentMatchRemindBeforeMinutes);
        public static int MatchComplaintMinutes => RuntimeSettings.Int(SettingKeys.TournamentMatchComplaintMinutes);
        public static int MinRestBetweenMatchesMinutes => RuntimeSettings.Int(SettingKeys.TournamentMinRestBetweenMatchesMinutes);
        public static int ScoreConfirmMinutes => RuntimeSettings.Int(SettingKeys.TournamentScoreConfirmMinutes);

        public static TimeSpan RegistrationLead => TimeSpan.FromMinutes(RegistrationLeadMinutes);
        public static TimeSpan DecisionWindow => TimeSpan.FromMinutes(DecisionWindowMinutes);
        public static TimeSpan ApprovalWindow => TimeSpan.FromMinutes(ApprovalWindowMinutes);
        public static TimeSpan MinRegistrationOpen => TimeSpan.FromMinutes(MinRegistrationOpenMinutes);
        public static TimeSpan MatchNoShowWait => TimeSpan.FromMinutes(MatchNoShowWaitMinutes);
        public static TimeSpan MatchRemindBefore => TimeSpan.FromMinutes(MatchRemindBeforeMinutes);
        public static TimeSpan MinRestBetweenMatches => TimeSpan.FromMinutes(MinRestBetweenMatchesMinutes);

        /// <summary>Hạn quyết định dạng chữ để ghi trong thông báo, vd "24 giờ", "15 phút"</summary>
        public static string DecisionWindowLabel => Label(DecisionWindowMinutes);

        public static string Label(int minutes) => minutes % 60 == 0 ? $"{minutes / 60} giờ" : $"{minutes} phút";
    }
}
