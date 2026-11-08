using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Nộp khảo sát toàn diện 1 môn</summary>
    public class SubmitSkillAssessmentRequest
    {
        /// <summary>Câu hỏi chung: mã câu → giá trị (xem GET /api/v1/ratings/assessments/questions/{sportId})</summary>
        public Dictionary<string, string>? Answers { get; set; }
        /// <summary>Kỹ thuật riêng của môn: TECH_1 .. TECH_5 → tự chấm 1 - 5</summary>
        public Dictionary<string, int>? Techniques { get; set; }
        /// <summary>Link ảnh bằng chứng thành tích (tối đa 5); cần có để được Elo khởi đầu trên 1400</summary>
        public List<string>? EvidenceUrls { get; set; }
    }

    /// <summary>Đánh giá trình độ thật của người cùng chơi so với Elo hiện tại</summary>
    public class SkillFeedbackRequest
    {
        public Guid RevieweeId { get; set; }
        /// <summary>Id kèo LFG, đơn đặt sân hoặc trận giải đã chơi cùng</summary>
        public Guid ContextId { get; set; }
        /// <summary>LOWER | ACCURATE | HIGHER</summary>
        public string Verdict { get; set; } = null!;
    }

    public class ReviewSkillAssessmentRequest
    {
        public bool Approve { get; set; }
        public string? Note { get; set; }
    }

    /// <summary>Admin xác nhận khai gian trình độ</summary>
    public class PenalizeSkillRequest
    {
        /// <summary>Elo mới (để trống = giữ Elo hiện tại)</summary>
        public int? NewRating { get; set; }
        public string Reason { get; set; } = null!;
        /// <summary>Báo cáo liên quan (nếu có)</summary>
        public Guid? ReportId { get; set; }
    }

    public class ClearRatingFlagRequest
    {
        public string? Note { get; set; }
    }
}
