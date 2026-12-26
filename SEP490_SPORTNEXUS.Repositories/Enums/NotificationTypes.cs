using System;
using System.Collections.Generic;
using System.Linq;

namespace SEP490_SPORTNEXUS_BE.Repositories.Enums
{
    /// <summary>Nhóm thông báo cố định (lưu dạng chuỗi trong NotificationLogs.Type) để FE lọc và gắn icon</summary>
    public static class NotificationTypes
    {
        public const string Booking = "BOOKING";
        public const string Lfg = "LFG";
        public const string Team = "TEAM";
        public const string Tournament = "TOURNAMENT";
        public const string Review = "REVIEW";
        public const string Community = "COMMUNITY";
        public const string Wallet = "WALLET";
        public const string Report = "REPORT";
        public const string System = "SYSTEM";

        public static readonly IReadOnlyList<string> All = new[] { Booking, Lfg, Team, Tournament, Review, Community, Wallet, Report, System };

        /// <summary>Các nhóm quan trọng, người dùng không được tắt</summary>
        public static readonly IReadOnlyList<string> Mandatory = new[] { Booking, Wallet, Report, System };

        /// <summary>Đưa giá trị tự do / cũ (vd TEAM_MODERATION, REVIEW_MODERATION, PUSH) về một nhóm cố định</summary>
        public static string Normalize(string? type)
        {
            var value = (type ?? "").Trim().ToUpperInvariant();
            var exact = All.FirstOrDefault(t => t == value);
            if (exact != null) return exact;
            return All.FirstOrDefault(t => value.StartsWith(t + "_", StringComparison.Ordinal)) ?? System;
        }
    }

    /// <summary>Loại đối tượng mà thông báo trỏ tới (FE dùng ReferenceType + ReferenceId để mở đúng màn hình)</summary>
    public static class NotificationReferenceTypes
    {
        public const string Booking = "BOOKING";
        public const string LfgCard = "LFG_CARD";
        public const string Team = "TEAM";
        public const string TeamInvitation = "TEAM_INVITATION";
        public const string Tournament = "TOURNAMENT";
        public const string FacilityReview = "FACILITY_REVIEW";
        public const string Facility = "FACILITY";
        public const string CommunityPost = "COMMUNITY_POST";
        public const string Report = "REPORT";
        public const string Wallet = "WALLET";
        /// <summary>Admin gợi ý mua gói đẩy tin: ReferenceId = PromotionRecommendation.Id (GET /api/v1/promotions/recommendations/{id} lấy gói + cơ sở để mở màn mua gói)</summary>
        public const string PromotionRecommendation = "PROMOTION_RECOMMENDATION";
        /// <summary>Voucher được tặng: ReferenceId = Voucher.Id (FE mở ví voucher)</summary>
        public const string Voucher = "VOUCHER";
        /// <summary>Lượt đẩy tin bị Admin gỡ: ReferenceId = Promotion.Id (FE mở lịch sử gói đẩy tin)</summary>
        public const string Promotion = "PROMOTION";
        /// <summary>Elo / khảo sát trình độ: ReferenceId = SportCategoryId (FE mở màn trình độ / khảo sát của môn đó)</summary>
        public const string SportRating = "SPORT_RATING";
        /// <summary>Văn bản chính sách vừa đổi: ReferenceId = PolicyDocument.Id (FE mở file trong GET /api/v1/master-data/policies)</summary>
        public const string Policy = "POLICY";
    }
}
