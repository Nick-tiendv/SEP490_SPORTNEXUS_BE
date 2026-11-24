using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Tournaments
{
    /// <summary>
    /// Câu hỏi khảo sát toàn diện (Admin thêm / sửa / xóa). Câu chung (ScoringRule = null) áp dụng mọi môn;
    /// câu kỹ thuật gắn với luật môn (BADMINTON, TENNIS, ... hoặc GENERIC cho môn chưa có bộ kỹ thuật riêng).
    /// Điểm: SINGLE_CHOICE lấy điểm đáp án đã chọn; SCALE_1_5 (tự chấm 1 - 5) = (điểm - 1) / 4 x MaxPoints.
    /// Tổng điểm quy về thang 0 - 100 rồi ra Elo khởi đầu. Đổi câu hỏi không làm thay đổi Elo của người đã làm.
    /// </summary>
    public class SkillQuestion : Entity<Guid>
    {
        /// <summary>Mã câu (chữ hoa, không trùng trong cùng phạm vi môn), vd YEARS, TECH_1</summary>
        [MaxLength(50)]
        public string Code { get; set; } = null!;

        [MaxLength(500)]
        public string Text { get; set; } = null!;

        /// <summary>SINGLE_CHOICE | SCALE_1_5</summary>
        [MaxLength(20)]
        public string Type { get; set; } = SkillQuestionTypes.SingleChoice;

        /// <summary>null = câu chung mọi môn; khác null = câu kỹ thuật của luật môn (BADMINTON, ..., GENERIC)</summary>
        [MaxLength(30)]
        public string? ScoringRule { get; set; }

        /// <summary>Điểm tối đa của câu SCALE_1_5</summary>
        public int MaxPoints { get; set; }

        public int OrderIndex { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? UpdatedAt { get; set; }

        public ICollection<SkillQuestionOption> Options { get; set; } = new List<SkillQuestionOption>();
    }

    /// <summary>Đáp án của câu SINGLE_CHOICE kèm điểm</summary>
    public class SkillQuestionOption : Entity<Guid>
    {
        public Guid QuestionId { get; set; }
        [ForeignKey(nameof(QuestionId))]
        public SkillQuestion Question { get; set; } = null!;

        /// <summary>Giá trị gửi lên khi trả lời (chữ hoa), vd OVER_5Y</summary>
        [MaxLength(50)]
        public string Value { get; set; } = null!;

        [MaxLength(200)]
        public string Label { get; set; } = null!;

        public int Points { get; set; }
        public int OrderIndex { get; set; }
    }

    public static class SkillQuestionTypes
    {
        public const string SingleChoice = "SINGLE_CHOICE";
        public const string Scale = "SCALE_1_5";
    }
}
