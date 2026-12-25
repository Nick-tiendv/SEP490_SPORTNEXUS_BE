using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Một quy tắc nghiệp vụ Admin cấu hình được (lưu trong bảng SystemSettings theo Key)</summary>
    /// <param name="ConfigPath">Khóa appsettings dùng làm mặc định khi DB chưa có giá trị (giữ tương thích cấu hình cũ)</param>
    public sealed record SettingDefinition(string Key, string Group, string Label, string Unit, decimal Default, decimal Min, decimal Max,
        bool IsInteger = true, string? ConfigPath = null);

    /// <summary>Tên key trong bảng SystemSettings</summary>
    public static class SettingKeys
    {
        // Đặt sân
        public const string CheckInOpenBeforeMinutes = PlatformSettings.CheckInOpenBeforeKey;
        public const string BookingReminderLeadMinutes = "BookingReminderLeadMinutes";
        public const string BookingSplitPaymentMinutes = "BookingSplitPaymentMinutes";
        public const string BookingRecurringMinSessions = "BookingRecurringMinSessions";
        public const string OvertimeGraceMinutes = "OvertimeGraceMinutes";
        public const string OvertimeBlockMinutes = "OvertimeBlockMinutes";
        public const string OvertimeQrWindowMinutes = "OvertimeQrWindowMinutes";
        public const string OvertimeOwnerRecordHours = "OvertimeOwnerRecordHours";
        public const string BookingComplaintHours = "BookingComplaintHours";

        // Người chơi hủy đặt sân
        public const string BookingCancelFullRefundDays = "BookingCancelFullRefundDays";
        public const string BookingCancelPartialRefundDays = "BookingCancelPartialRefundDays";
        public const string BookingCancelPartialRefundPercent = "BookingCancelPartialRefundPercent";
        public const string BookingCancelLateRefundHours = "BookingCancelLateRefundHours";
        public const string BookingCancelLateRefundPercent = "BookingCancelLateRefundPercent";

        // Tự cấm đặt sân khi hủy liên tục
        public const string BookingBanCountWindowDays = "BookingBanCountWindowDays";
        public const string BookingBanLateCancelThreshold = "BookingBanLateCancelThreshold";
        public const string BookingBanAnyCancelThreshold = "BookingBanAnyCancelThreshold";
        public const string BookingBanDays = "BookingBanDays";
        public const string BookingBanRepeatWindowDays = "BookingBanRepeatWindowDays";
        public const string BookingBanFairPlayPenalty = "BookingBanFairPlayPenalty";

        // Chủ sân / cơ sở
        public const string OwnerLateCancelHours = "OwnerLateCancelHours";
        public const string OwnerLateCancelFinePercent = "OwnerLateCancelFinePercent";
        public const string OwnerCancelFinePercent = "OwnerCancelFinePercent";
        public const string OwnerCancelVoucherPercent = PlatformSettings.OwnerCancelVoucherPercentKey;
        public const string ForceMajeureVoucherPercent = PlatformSettings.ForceMajeureVoucherPercentKey;
        public const string FacilitySuspensionOwnerResponseHours = "FacilitySuspensionOwnerResponseHours";
        public const string ShopOrderHoldHours = "ShopOrderHoldHours";

        // Ghép kèo (LFG)
        public const string LfgLockMinutes = "LfgLockMinutes";
        public const string LfgExpiredHostPenaltyPercent = "LfgExpiredHostPenaltyPercent";
        public const string LfgAbsorbReminderHours = "LfgAbsorbReminderHours";
        public const string LfgInviteWindowHours = "LfgInviteWindowHours";
        public const string LfgEscrowReleaseGraceHours = "LfgEscrowReleaseGraceHours";
        public const string LfgHostCancelVoucherPercent = PlatformSettings.LfgHostCancelVoucherPercentKey;
        public const string FairPlayMinClaimScore = FairPlayRules.MinClaimScoreKey;

        // Giải đấu
        public const string TournamentRegistrationLeadMinutes = "TournamentRegistrationLeadMinutes";
        public const string TournamentDecisionWindowMinutes = "TournamentDecisionWindowMinutes";
        public const string TournamentApprovalWindowMinutes = "TournamentApprovalWindowMinutes";
        public const string TournamentMinRegistrationOpenMinutes = "TournamentMinRegistrationOpenMinutes";
        public const string TournamentCheckInOpenBeforeMinutes = "TournamentCheckInOpenBeforeMinutes";
        public const string TournamentMatchNoShowWaitMinutes = "TournamentMatchNoShowWaitMinutes";
        public const string TournamentMatchRemindBeforeMinutes = "TournamentMatchRemindBeforeMinutes";
        public const string TournamentMatchComplaintMinutes = "TournamentMatchComplaintMinutes";
        public const string TournamentMinRestBetweenMatchesMinutes = "TournamentMinRestBetweenMatchesMinutes";
        public const string TournamentScoreConfirmMinutes = "TournamentScoreConfirmMinutes";
        public const string TournamentTravelSpeedKmh = "TournamentTravelSpeedKmh";
        public const string TournamentCallLeadMinutes = "TournamentCallLeadMinutes";
        public const string TournamentAutoRunEarlyMinutes = "TournamentAutoRunEarlyMinutes";
        public const string TournamentLateCheckInMinutes = "TournamentLateCheckInMinutes";
        public const string TournamentOverrunPercent = "TournamentOverrunPercent";
        public const string TournamentRefereeRatingHours = "TournamentRefereeRatingHours";
        public const string TournamentRedCardFairPlayPenalty = "TournamentRedCardFairPlayPenalty";
        public const string TournamentMatchEscalationHours = "TournamentMatchEscalationHours";
        public const string TournamentMinOrganizerFairPlay = "TournamentMinOrganizerFairPlay";
        public const string TournamentMaxPendingPerOrganizer = "TournamentMaxPendingPerOrganizer";
        public const string TournamentMaxDays = "TournamentMaxDays";
        public const string TournamentOrganizerCancelWindowDays = "TournamentOrganizerCancelWindowDays";
        public const string TournamentOrganizerCancelBanThreshold = "TournamentOrganizerCancelBanThreshold";
        public const string TournamentOrganizerBanDays = "TournamentOrganizerBanDays";
        public const string TournamentUrgentCancelDays = "TournamentUrgentCancelDays";
        public const string TournamentShortOfPlayersMinRentRefundPercent = "TournamentShortOfPlayersMinRentRefundPercent";
        public const string TournamentRentalOverdueRemindHours = "TournamentRentalOverdueRemindHours";
        public const string TournamentRentalOverdueAdminHours = "TournamentRentalOverdueAdminHours";

        // Tài chính
        public const string BookingFeePercent = PlatformSettings.BookingFeePercentKey;
        public const string WalletMinDeposit = "WalletMinDeposit";
        public const string WalletMaxDeposit = "WalletMaxDeposit";
        public const string WithdrawalPlayerMin = "WithdrawalPlayerMin";
        public const string WithdrawalPlayerFee = "WithdrawalPlayerFee";
        public const string WithdrawalOwnerMin = "WithdrawalOwnerMin";

        // Cộng đồng, đánh giá, đội
        public const string FacilityReviewEditHours = "FacilityReviewEditHours";
        public const string CommentEditMinutes = "CommentEditMinutes";
        public const string SkillFeedbackHours = "SkillFeedbackHours";
        public const string SkillRetakeDays = "SkillRetakeDays";
        public const string TeamInvitationExpiryDays = "TeamInvitationExpiryDays";
    }

    /// <summary>
    /// Giá trị đang áp dụng của các quy tắc nghiệp vụ, giữ trong bộ nhớ để đọc đồng bộ ở mọi nơi.
    /// Thứ tự ưu tiên: giá trị Admin lưu trong SystemSettings > appsettings (ConfigPath) > mặc định trong danh mục.
    /// Nạp lúc khởi động (<see cref="Load"/>) và cập nhật ngay khi Admin lưu (<see cref="Apply"/>, gọi trong PlatformSettings.SetAsync).
    /// Đổi giá trị áp dụng cho mọi thao tác xảy ra sau đó.
    /// </summary>
    public static class RuntimeSettings
    {
        public const string GroupBooking = "BOOKING";
        public const string GroupBookingCancel = "BOOKING_CANCEL";
        public const string GroupBookingBan = "BOOKING_BAN";
        public const string GroupOwner = "OWNER";
        public const string GroupLfg = "LFG";
        public const string GroupTournament = "TOURNAMENT";
        public const string GroupFinance = "FINANCE";
        public const string GroupCommunity = "COMMUNITY";

        public static readonly IReadOnlyDictionary<string, string> GroupLabels = new Dictionary<string, string>
        {
            [GroupBooking] = "Đặt sân",
            [GroupBookingCancel] = "Người chơi hủy đặt sân",
            [GroupBookingBan] = "Tự cấm đặt sân khi hủy liên tục",
            [GroupOwner] = "Chủ sân / cơ sở",
            [GroupLfg] = "Ghép kèo (LFG)",
            [GroupTournament] = "Giải đấu",
            [GroupFinance] = "Tài chính",
            [GroupCommunity] = "Cộng đồng, đánh giá, đội"
        };

        private const decimal MaxMoney = 1_000_000_000m;

        public static readonly IReadOnlyList<SettingDefinition> Definitions = new List<SettingDefinition>
        {
            new(SettingKeys.CheckInOpenBeforeMinutes, GroupBooking, "Mở check-in trước giờ chơi", "phút", PlatformSettings.DefaultCheckInOpenBeforeMinutes, 0, PlatformSettings.MaxCheckInOpenBeforeMinutes),
            new(SettingKeys.BookingReminderLeadMinutes, GroupBooking, "Nhắc lịch chơi trước giờ chơi", "phút", 120, 5, 1440, ConfigPath: "Booking:ReminderLeadMinutes"),
            new(SettingKeys.BookingSplitPaymentMinutes, GroupBooking, "Hạn góp tiền đơn chia tiền", "phút", 30, 5, 1440),
            new(SettingKeys.BookingRecurringMinSessions, GroupBooking, "Số buổi tối thiểu của gói định kỳ", "buổi", 4, 2, 52),
            new(SettingKeys.OvertimeGraceMinutes, GroupBooking, "Chơi lố: số phút đầu miễn phụ phí", "phút", 10, 0, 60),
            new(SettingKeys.OvertimeBlockMinutes, GroupBooking, "Chơi lố: làm tròn phụ phí theo block", "phút", 15, 1, 120),
            new(SettingKeys.OvertimeQrWindowMinutes, GroupBooking, "Chơi lố: còn quét check-out được tới sau giờ hết ca", "phút", 120, 0, 480),
            new(SettingKeys.OvertimeOwnerRecordHours, GroupBooking, "Chơi lố: chủ sân ghi nhận giờ ra thủ công trong vòng sau giờ hết ca", "giờ", 24, 1, 168),
            new(SettingKeys.BookingComplaintHours, GroupBooking, "Hạn khiếu nại đơn sau khi hết ca (tiền chuyển cho chủ sân sau hạn này)", "giờ", 24, 0, 168, ConfigPath: "Wallet:BookingSettlementHoldHours"),

            new(SettingKeys.BookingCancelFullRefundDays, GroupBookingCancel, "Hủy trước từ mốc này: hoàn 100%", "ngày", 7, 1, 60),
            new(SettingKeys.BookingCancelPartialRefundDays, GroupBookingCancel, "Mốc hoàn một phần", "ngày", 3, 1, 60),
            new(SettingKeys.BookingCancelPartialRefundPercent, GroupBookingCancel, "% hoàn ở mốc hoàn một phần", "%", 80, 0, 100),
            new(SettingKeys.BookingCancelLateRefundHours, GroupBookingCancel, "Mốc hủy muộn (dưới mốc này: đơn lẻ hoàn 0%, gói định kỳ không được hủy)", "giờ", 48, 0, 720),
            new(SettingKeys.BookingCancelLateRefundPercent, GroupBookingCancel, "% hoàn ở mốc hủy muộn", "%", 50, 0, 100),

            new(SettingKeys.BookingBanCountWindowDays, GroupBookingBan, "Khoảng đếm số lượt hủy", "ngày", 30, 1, 365),
            new(SettingKeys.BookingBanLateCancelThreshold, GroupBookingBan, "Số lượt hủy muộn (dưới mốc hoàn 100%) để bị cấm", "lượt", 3, 1, 100),
            new(SettingKeys.BookingBanAnyCancelThreshold, GroupBookingBan, "Số lượt hủy bất kỳ để bị cấm", "lượt", 5, 1, 100),
            new(SettingKeys.BookingBanDays, GroupBookingBan, "Thời gian cấm đặt sân", "ngày", 7, 1, 365),
            new(SettingKeys.BookingBanRepeatWindowDays, GroupBookingBan, "Bị cấm lại trong khoảng này tính là tái phạm", "ngày", 90, 1, 365),
            new(SettingKeys.BookingBanFairPlayPenalty, GroupBookingBan, "Điểm Fair Play bị trừ khi bị cấm", "điểm", 15, 0, 100),

            new(SettingKeys.OwnerLateCancelHours, GroupOwner, "Chủ sân hủy ca dưới mốc này là hủy muộn", "giờ", 48, 0, 720),
            new(SettingKeys.OwnerLateCancelFinePercent, GroupOwner, "Phạt chủ sân hủy muộn (% giá trị đơn)", "%", 20, 0, 100),
            new(SettingKeys.OwnerCancelFinePercent, GroupOwner, "Phạt chủ sân hủy (% giá trị đơn)", "%", 10, 0, 100),
            new(SettingKeys.OwnerCancelVoucherPercent, GroupOwner, "Voucher tặng khách khi chủ sân hủy ca", "%", 10, 1, 100),
            new(SettingKeys.ForceMajeureVoucherPercent, GroupOwner, "Voucher tặng khách khi hủy do bất khả kháng", "%", 5, 1, 100),
            new(SettingKeys.FacilitySuspensionOwnerResponseHours, GroupOwner, "Hạn chủ sân phản hồi khiếu nại trước khi cơ sở bị tạm ngưng", "giờ", 48, 1, 720),
            new(SettingKeys.ShopOrderHoldHours, GroupOwner, "Giữ đơn mua tại sân chưa nhận (quá hạn tự hủy)", "giờ", 24, 1, 720),

            new(SettingKeys.LfgLockMinutes, GroupLfg, "Chốt kèo trước giờ chơi", "phút", LfgRules.DefaultLockMinutes, 0, 20160, ConfigPath: "Lfg:LockMinutes"),
            new(SettingKeys.LfgExpiredHostPenaltyPercent, GroupLfg, "Kèo tự hủy vì thiếu người: % tiền sân chủ kèo không được hoàn", "%", 50, 0, 100),
            new(SettingKeys.LfgAbsorbReminderHours, GroupLfg, "Nhắc chủ kèo trước mốc chốt", "giờ", 6, 1, 168),
            new(SettingKeys.LfgInviteWindowHours, GroupLfg, "Hạn lời mời vào kèo", "giờ", 24, 1, 168),
            new(SettingKeys.LfgEscrowReleaseGraceHours, GroupLfg, "Giữ tiền kèo sau giờ chơi trước khi chuyển", "giờ", 2, 0, 168, ConfigPath: "Lfg:EscrowReleaseGraceHours"),
            new(SettingKeys.LfgHostCancelVoucherPercent, GroupLfg, "Voucher tặng người tham gia khi chủ kèo hủy", "%", 5, 1, 100),
            new(SettingKeys.FairPlayMinClaimScore, GroupLfg, "Điểm Fair Play tối thiểu để tạo / nhận kèo (0 = không chặn)", "điểm", FairPlayRules.DefaultMinClaimScore, 0, FairPlayRules.MaxScore, IsInteger: false),

            new(SettingKeys.TournamentRegistrationLeadMinutes, GroupTournament, "Hạn đăng ký mặc định trước giờ bắt đầu", "phút", TournamentRules.DefaultRegistrationLeadMinutes, 0, 43200, ConfigPath: "Tournament:RegistrationLeadMinutes"),
            new(SettingKeys.TournamentDecisionWindowMinutes, GroupTournament, "Hạn Ban tổ chức quyết định khi thiếu người", "phút", TournamentRules.DefaultDecisionWindowMinutes, 1, 43200, ConfigPath: "Tournament:DecisionWindowMinutes"),
            new(SettingKeys.TournamentApprovalWindowMinutes, GroupTournament, "Hạn Admin duyệt giải", "phút", TournamentRules.DefaultApprovalWindowMinutes, 1, 43200, ConfigPath: "Tournament:ApprovalWindowMinutes"),
            new(SettingKeys.TournamentMinRegistrationOpenMinutes, GroupTournament, "Thời gian nhận đăng ký tối thiểu", "phút", TournamentRules.DefaultMinRegistrationOpenMinutes, 0, 43200, ConfigPath: "Tournament:MinRegistrationOpenMinutes"),
            new(SettingKeys.TournamentCheckInOpenBeforeMinutes, GroupTournament, "Mở điểm danh trận trước giờ trận", "phút", TournamentRules.DefaultCheckInOpenBeforeMinutes, 0, 1440, ConfigPath: "Tournament:CheckInOpenBeforeMinutes"),
            new(SettingKeys.TournamentMatchNoShowWaitMinutes, GroupTournament, "Chờ bên vắng trước khi xử thua", "phút", TournamentRules.DefaultMatchNoShowWaitMinutes, 1, 1440, ConfigPath: "Tournament:MatchNoShowWaitMinutes"),
            new(SettingKeys.TournamentMatchRemindBeforeMinutes, GroupTournament, "Nhắc người thi đấu trước giờ trận", "phút", TournamentRules.DefaultMatchRemindBeforeMinutes, 1, 1440, ConfigPath: "Tournament:MatchRemindBeforeMinutes"),
            new(SettingKeys.TournamentMatchComplaintMinutes, GroupTournament, "Hạn khiếu nại kết quả trận (khi giải không đặt riêng)", "phút", TournamentRules.DefaultMatchComplaintMinutes, 1, 1440, ConfigPath: "Tournament:MatchComplaintMinutes"),
            new(SettingKeys.TournamentMinRestBetweenMatchesMinutes, GroupTournament, "Nghỉ tối thiểu giữa 2 trận của cùng đấu thủ", "phút", TournamentRules.DefaultMinRestBetweenMatchesMinutes, 0, 1440, ConfigPath: "Tournament:MinRestBetweenMatchesMinutes"),
            new(SettingKeys.TournamentScoreConfirmMinutes, GroupTournament, "Hạn đối thủ xác nhận tỉ số tự báo trước khi tự chốt", "phút", TournamentRules.DefaultScoreConfirmMinutes, 1, 1440),
            new(SettingKeys.TournamentTravelSpeedKmh, GroupTournament, "Tốc độ di chuyển giữa 2 cơ sở khi xếp lịch giải nhiều cơ sở", "km/h", TournamentRules.DefaultTravelSpeedKmh, 5, 100),
            new(SettingKeys.TournamentCallLeadMinutes, GroupTournament, "Gọi trận ra sân trước giờ đá", "phút", TournamentRules.DefaultCallLeadMinutes, 1, 120),
            new(SettingKeys.TournamentAutoRunEarlyMinutes, GroupTournament, "Tự điều phối: gọi trận sớm hơn giờ dự kiến tối đa", "phút", TournamentRules.DefaultAutoRunEarlyMinutes, 0, 720),
            new(SettingKeys.TournamentLateCheckInMinutes, GroupTournament, "Báo sự cố khi quá giờ trận mà chưa điểm danh", "phút", TournamentRules.DefaultLateCheckInMinutes, 1, 240),
            new(SettingKeys.TournamentOverrunPercent, GroupTournament, "Báo sự cố khi trận kéo dài quá % thời lượng dự kiến", "%", TournamentRules.DefaultOverrunPercent, 100, 500),
            new(SettingKeys.TournamentRefereeRatingHours, GroupTournament, "Hạn chấm trọng tài sau trận", "giờ", TournamentRules.DefaultRefereeRatingHours, 1, 168),
            new(SettingKeys.TournamentRedCardFairPlayPenalty, GroupTournament, "Điểm Fair Play bị trừ khi nhận thẻ đỏ (0 = không trừ)", "điểm", TournamentRules.DefaultRedCardFairPlayPenalty, 0, 100),
            new(SettingKeys.TournamentMatchEscalationHours, GroupTournament, "Hạn Ban tổ chức xử lý khiếu nại trận / hạn yêu cầu Admin phân xử", "giờ", 24, 1, 168),
            new(SettingKeys.TournamentMinOrganizerFairPlay, GroupTournament, "Điểm Fair Play tối thiểu để tổ chức giải", "điểm", 80, 0, 100),
            new(SettingKeys.TournamentMaxPendingPerOrganizer, GroupTournament, "Số giải chờ duyệt tối đa của 1 Ban tổ chức", "giải", 2, 1, 20),
            new(SettingKeys.TournamentMaxDays, GroupTournament, "Giải kéo dài tối đa", "ngày", 30, 1, 90),
            new(SettingKeys.TournamentOrganizerCancelWindowDays, GroupTournament, "Khoảng đếm số lần Ban tổ chức hủy giải", "ngày", 60, 1, 365),
            new(SettingKeys.TournamentOrganizerCancelBanThreshold, GroupTournament, "Số lần hủy giải để bị cấm tổ chức", "lần", 2, 1, 20),
            new(SettingKeys.TournamentOrganizerBanDays, GroupTournament, "Thời gian cấm tổ chức giải", "ngày", 90, 1, 365),
            new(SettingKeys.TournamentUrgentCancelDays, GroupTournament, "Hủy giải còn dưới mốc này tới ngày bắt đầu thì báo khẩn chủ sân + Admin", "ngày", 7, 1, 60),
            new(SettingKeys.TournamentShortOfPlayersMinRentRefundPercent, GroupTournament, "% hoàn tối thiểu tiền thuê ca chưa đá khi giải hủy vì thiếu người", "%", 50, 0, 100),
            new(SettingKeys.TournamentRentalOverdueRemindHours, GroupTournament, "Nhắc Ban tổ chức kết thúc giải sau ngày kết thúc", "giờ", 24, 1, 720),
            new(SettingKeys.TournamentRentalOverdueAdminHours, GroupTournament, "Báo Admin khi giải quá ngày kết thúc", "giờ", 48, 1, 720),

            new(SettingKeys.BookingFeePercent, GroupFinance, "Hoa hồng nền tảng trên đơn đặt sân", "%", PlatformSettings.DefaultBookingFeePercent, 0, 50, IsInteger: false, ConfigPath: "Wallet:BookingFeePercent"),
            new(SettingKeys.WalletMinDeposit, GroupFinance, "Nạp ví tối thiểu", "Điểm", 10_000m, 1_000m, MaxMoney),
            new(SettingKeys.WalletMaxDeposit, GroupFinance, "Nạp ví tối đa mỗi lần", "Điểm", 50_000_000m, 1_000m, MaxMoney),
            new(SettingKeys.WithdrawalPlayerMin, GroupFinance, "Người chơi rút tối thiểu", "Điểm", 200_000m, 0, MaxMoney),
            new(SettingKeys.WithdrawalPlayerFee, GroupFinance, "Phí rút tiền của người chơi", "Điểm", 5_000m, 0, MaxMoney),
            new(SettingKeys.WithdrawalOwnerMin, GroupFinance, "Chủ sân rút tối thiểu", "Điểm", 50_000m, 0, MaxMoney, ConfigPath: "Wallet:MinWithdrawal"),

            new(SettingKeys.FacilityReviewEditHours, GroupCommunity, "Hạn sửa đánh giá cơ sở", "giờ", 48, 1, 720),
            new(SettingKeys.CommentEditMinutes, GroupCommunity, "Hạn sửa bình luận", "phút", 15, 1, 1440),
            new(SettingKeys.SkillFeedbackHours, GroupCommunity, "Hạn đánh giá trình độ sau trận", "giờ", 72, 1, 720),
            new(SettingKeys.SkillRetakeDays, GroupCommunity, "Làm lại khảo sát trình độ sau", "ngày", 90, 0, 365),
            new(SettingKeys.TeamInvitationExpiryDays, GroupCommunity, "Hạn lời mời vào đội", "ngày", 7, 1, 60)
        };

        public static readonly IReadOnlyDictionary<string, SettingDefinition> ByKey = Definitions.ToDictionary(d => d.Key);

        private static readonly ConcurrentDictionary<string, decimal> Baseline = new();
        private static readonly ConcurrentDictionary<string, decimal> Values = new();

        /// <summary>Giá trị đang áp dụng</summary>
        public static decimal Get(string key) =>
            Values.TryGetValue(key, out var v) ? v : DefaultOf(key);

        public static int Int(string key) => (int)Get(key);

        public static TimeSpan Minutes(string key) => TimeSpan.FromMinutes((double)Get(key));
        public static TimeSpan Hours(string key) => TimeSpan.FromHours((double)Get(key));
        public static TimeSpan Days(string key) => TimeSpan.FromDays((double)Get(key));

        /// <summary>Mặc định khi Admin chưa đặt: appsettings nếu hợp lệ, không thì mặc định trong danh mục</summary>
        public static decimal DefaultOf(string key) =>
            Baseline.TryGetValue(key, out var v) ? v : ByKey[key].Default;

        /// <summary>Nạp lúc khởi động từ appsettings và các dòng SystemSettings đã lưu</summary>
        public static void Load(IConfiguration? configuration, IReadOnlyDictionary<string, string> stored)
        {
            foreach (var def in Definitions)
            {
                var baseline = def.ConfigPath != null && TryParse(def, configuration?[def.ConfigPath], out var cfg) ? cfg : def.Default;
                Baseline[def.Key] = baseline;
                Values[def.Key] = stored.TryGetValue(def.Key, out var raw) && TryParse(def, raw, out var db) ? db : baseline;
            }
        }

        /// <summary>Áp ngay giá trị Admin vừa lưu; key ngoài danh mục hoặc giá trị không hợp lệ thì bỏ qua</summary>
        public static void Apply(string key, string value)
        {
            if (ByKey.TryGetValue(key, out var def) && TryParse(def, value, out var v)) Values[key] = v;
        }

        /// <summary>Giá trị hợp lệ: là số, đúng kiểu nguyên nếu cần, nằm trong [Min, Max]</summary>
        public static bool TryParse(SettingDefinition def, string? raw, out decimal value)
        {
            value = 0;
            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)) return false;
            if (!IsValid(def, v)) return false;
            value = v;
            return true;
        }

        public static bool IsValid(SettingDefinition def, decimal v) =>
            v >= def.Min && v <= def.Max && (!def.IsInteger || v == decimal.Truncate(v));

        /// <summary>
        /// Ràng buộc giữa các key (áp lên bộ giá trị sau khi lưu); null = hợp lệ.
        /// <paramref name="get"/> trả giá trị sau khi lưu của một key
        /// </summary>
        public static string? ValidateCombination(Func<string, decimal> get)
        {
            var fullHours = get(SettingKeys.BookingCancelFullRefundDays) * 24;
            var partialHours = get(SettingKeys.BookingCancelPartialRefundDays) * 24;
            var lateHours = get(SettingKeys.BookingCancelLateRefundHours);
            if (!(fullHours > partialHours && partialHours > lateHours))
                return "Mốc hủy phải giảm dần: mốc hoàn 100% > mốc hoàn một phần > mốc hủy muộn.";
            if (get(SettingKeys.BookingCancelPartialRefundPercent) < get(SettingKeys.BookingCancelLateRefundPercent))
                return "% hoàn ở mốc hoàn một phần không được nhỏ hơn % hoàn ở mốc hủy muộn.";
            if (get(SettingKeys.WalletMinDeposit) > get(SettingKeys.WalletMaxDeposit))
                return "Nạp ví tối thiểu không được lớn hơn nạp ví tối đa.";
            if (get(SettingKeys.WithdrawalPlayerFee) >= get(SettingKeys.WithdrawalPlayerMin) && get(SettingKeys.WithdrawalPlayerMin) > 0)
                return "Phí rút tiền của người chơi phải nhỏ hơn số tiền rút tối thiểu.";
            if (get(SettingKeys.TournamentRentalOverdueRemindHours) >= get(SettingKeys.TournamentRentalOverdueAdminHours))
                return "Mốc nhắc Ban tổ chức kết thúc giải phải sớm hơn mốc báo Admin.";
            if (get(SettingKeys.OvertimeQrWindowMinutes) > get(SettingKeys.OvertimeOwnerRecordHours) * 60)
                return "Thời gian còn quét check-out được không được dài hơn hạn chủ sân ghi nhận giờ ra thủ công.";
            return null;
        }

        /// <summary>Định dạng giá trị để ghi vào DB / thông báo</summary>
        public static string Format(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
