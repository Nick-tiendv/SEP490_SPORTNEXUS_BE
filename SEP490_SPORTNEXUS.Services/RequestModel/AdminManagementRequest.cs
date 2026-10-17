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

    /// <summary>Cấm Flash Claim: Days = null là cấm vô thời hạn</summary>
    public class ClaimBanRequest
    {
        public string? Reason { get; set; }
        public int? Days { get; set; }
    }

    public class FairPlaySettingsRequest
    {
        public decimal MinClaimScore { get; set; }
    }
}
