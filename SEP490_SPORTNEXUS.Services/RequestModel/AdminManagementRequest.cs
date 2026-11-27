using System;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Cộng (dương) / trừ (âm) điểm Fair Play, bắt buộc ghi lý do</summary>
    public class AdjustFairPlayRequest
    {
        public decimal Delta { get; set; }
        public string? Reason { get; set; }
    }

    public class ReasonRequest
    {
        public string? Reason { get; set; }
    }

    /// <summary>Admin hủy giải: RentRefundPercent = % hoàn tiền thuê các ca chưa đá cho Ban tổ chức (0-100, bỏ trống = 100)</summary>
    public class AdminCancelTournamentRequest : ReasonRequest
    {
        public decimal? RentRefundPercent { get; set; }
    }

    /// <summary>Cấm Flash Claim: Days = null là cấm vô thời hạn</summary>
    public class ClaimBanRequest
    {
        public string? Reason { get; set; }
        public int? Days { get; set; }
    }

    public class FairPlaySettingsRequest
    {
        /// <summary>Điểm Fair Play tối thiểu để tạo kèo / nhận suất LFG (0 - 100, 0 = không chặn, mặc định 30). Bỏ trống khi cập nhật = giữ nguyên</summary>
        public decimal? MinClaimScore { get; set; }
        /// <summary>Mở check-in trước giờ chơi bao nhiêu phút (0 - 180). Bỏ trống khi cập nhật = giữ nguyên</summary>
        public int? CheckInOpenBeforeMinutes { get; set; }
    }
}
