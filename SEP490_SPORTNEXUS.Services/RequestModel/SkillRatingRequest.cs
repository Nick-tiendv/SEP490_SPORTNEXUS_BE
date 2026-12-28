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

    /// <summary>Admin thêm / sửa câu hỏi khảo sát toàn diện</summary>
    public class SkillQuestionRequest
    {
        /// <summary>Mã câu (chữ hoa, số, _), không trùng trong cùng phạm vi; là khóa trong answers / techniques khi trả lời</summary>
        public string? Code { get; set; }
        public string? Text { get; set; }
        /// <summary>SINGLE_CHOICE (chọn 1 đáp án, gửi trong answers) | SCALE_1_5 (tự chấm 1 - 5, gửi trong techniques)</summary>
        public string? Type { get; set; }
        /// <summary>Bỏ trống / COMMON = câu chung mọi môn; BADMINTON, TENNIS, PICKLEBALL, ... = câu kỹ thuật của môn; GENERIC = môn chưa có bộ riêng</summary>
        public string? ScoringRule { get; set; }
        /// <summary>Điểm tối đa (câu SCALE_1_5): điểm = (tự chấm - 1) / 4 x maxPoints</summary>
        public int? MaxPoints { get; set; }
        public int? OrderIndex { get; set; }
        /// <summary>false = tạm ẩn khỏi khảo sát</summary>
        public bool? IsActive { get; set; }
        /// <summary>Đáp án (câu SINGLE_CHOICE, 2 - 10 đáp án)</summary>
        public List<SkillQuestionOptionRequest>? Options { get; set; }
    }

    public class SkillQuestionOptionRequest
    {
        public string? Value { get; set; }
        public string? Label { get; set; }
        public int Points { get; set; }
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

    /// <summary>Admin đặt lại Elo của 1 người chơi / đội (không phải phạt)</summary>
    public class SetRatingRequest
    {
        /// <summary>Elo mới, từ mức thấp nhất trong cấu hình (EloFloor) đến 3000</summary>
        public int? Rating { get; set; }
        /// <summary>Lý do (bắt buộc, tối đa 500 ký tự), người chơi thấy trong thông báo</summary>
        public string? Reason { get; set; }
    }

    public class ClearRatingFlagRequest
    {
        public string? Note { get; set; }
    }

    /// <summary>Admin gỡ phạt khai gian khi phạt nhầm</summary>
    public class RevokeSkillPenaltyRequest
    {
        public string Reason { get; set; } = null!;
        /// <summary>true (mặc định): trả Elo về mức trước khi phạt</summary>
        public bool RestoreRating { get; set; } = true;
    }
}
