using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    public class AssessmentOptionResponse
    {
        public string Value { get; set; } = null!;
        public string Label { get; set; } = null!;
    }

    public class AssessmentQuestionResponse
    {
        public string Code { get; set; } = null!;
        public string Question { get; set; } = null!;
        /// <summary>SINGLE_CHOICE | SCALE_1_5</summary>
        public string Type { get; set; } = null!;
        public List<AssessmentOptionResponse> Options { get; set; } = new();
    }

    public class SkillQuestionOptionResponse
    {
        public string Value { get; set; } = null!;
        public string Label { get; set; } = null!;
        public int Points { get; set; }
    }

    public class SkillQuestionResponse
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = null!;
        public string Text { get; set; } = null!;
        public string Type { get; set; } = null!;
        /// <summary>null = câu chung mọi môn</summary>
        public string? ScoringRule { get; set; }
        public int MaxPoints { get; set; }
        public int OrderIndex { get; set; }
        public bool IsActive { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
        public List<SkillQuestionOptionResponse> Options { get; set; } = new();
    }

    public class SkillQuestionListResponse
    {
        /// <summary>Phiên bản bộ câu hỏi hiện tại (tăng mỗi lần sửa)</summary>
        public int FormVersion { get; set; }
        public List<SkillQuestionResponse> Questions { get; set; } = new();
    }

    public class AssessmentFormResponse
    {
        public Guid SportCategoryId { get; set; }
        public string SportName { get; set; } = null!;
        public List<AssessmentQuestionResponse> Questions { get; set; } = new();
        /// <summary>Khảo sát hiện có (null = chưa làm)</summary>
        public SkillAssessmentResponse? Current { get; set; }
        /// <summary>Lý do chưa làm / làm lại được (null = được làm)</summary>
        public string? BlockedReason { get; set; }
    }

    public class SkillAssessmentResponse
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public string? FullName { get; set; }
        public Guid SportCategoryId { get; set; }
        public string? SportName { get; set; }
        public int Score { get; set; }
        public int ComputedRating { get; set; }
        public int AssignedRating { get; set; }
        public string SkillLevel { get; set; } = null!;
        public List<string> Flags { get; set; } = new();
        public List<string> EvidenceUrls { get; set; } = new();
        public string EvidenceStatus { get; set; } = null!;
        public string? ReviewNote { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        /// <summary>Phiên bản bộ câu hỏi lúc làm khảo sát</summary>
        public int FormVersion { get; set; }
        /// <summary>
        /// Chi tiết từng câu: câu hỏi, đáp án đã chọn, điểm gốc của câu (trước khi trừ điểm mâu thuẫn, xem Flags).
        /// Bài làm từ trước khi có tính năng này: lấy chữ câu hỏi / đáp án theo bộ câu hỏi hiện tại (IsSnapshot = false)
        /// </summary>
        public List<AssessmentAnswerDetailResponse> Answers { get; set; } = new();
    }

    public class AssessmentAnswerDetailResponse
    {
        public string Code { get; set; } = null!;
        public string? Question { get; set; }
        /// <summary>SINGLE_CHOICE | SCALE_1_5</summary>
        public string Type { get; set; } = null!;
        /// <summary>Giá trị đã chọn (mã đáp án hoặc 1 - 5)</summary>
        public string? Value { get; set; }
        /// <summary>Chữ đáp án (câu tự chấm: "4/5")</summary>
        public string? Answer { get; set; }
        public double? Points { get; set; }
        public double? MaxPoints { get; set; }
        /// <summary>true = lưu đúng nội dung lúc làm; false = suy ra từ bộ câu hỏi hiện tại (bài làm cũ)</summary>
        public bool IsSnapshot { get; set; }
    }

    public class FlaggedRatingResponse
    {
        public Guid RatingId { get; set; }
        public string OwnerType { get; set; } = null!;
        public Guid OwnerId { get; set; }
        public string? OwnerName { get; set; }
        public Guid SportCategoryId { get; set; }
        public string? SportName { get; set; }
        public int Rating { get; set; }
        public int RatedMatches { get; set; }
        public string? FlagReason { get; set; }
        public DateTimeOffset? FlaggedAt { get; set; }
    }
}
