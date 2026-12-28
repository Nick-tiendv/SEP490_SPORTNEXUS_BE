using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using System;
using System.ComponentModel.DataAnnotations;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant
{
    /// <summary>Nội dung trợ lý AI dùng để trả lời, Admin quản lý</summary>
    public class AiKnowledgeEntry : Entity<Guid>
    {
        /// <summary>Kiến thức: AI đọc rồi tự viết câu trả lời</summary>
        public const string Knowledge = "KNOWLEDGE";
        /// <summary>Câu trả lời soạn sẵn: AI chỉ nhận ra câu hỏi, người dùng nhận đúng nguyên văn Admin viết</summary>
        public const string Answer = "ANSWER";
        /// <summary>Lời chào đầu cuộc trò chuyện (chỉ có 1)</summary>
        public const string Greeting = "GREETING";
        /// <summary>Câu hỏi gợi ý để người dùng bấm (nội dung nằm ở Title)</summary>
        public const string Suggestion = "SUGGESTION";

        /// <summary>KNOWLEDGE | ANSWER | GREETING | SUGGESTION</summary>
        [Required, MaxLength(20)]
        public string Kind { get; set; } = Knowledge;

        /// <summary>KNOWLEDGE: chủ đề; ANSWER: câu hỏi mẫu; SUGGESTION: câu gợi ý</summary>
        [Required, MaxLength(255)]
        public string Title { get; set; } = null!;

        /// <summary>Có thể chứa {{TênBiến}}, thay bằng giá trị cấu hình đang áp dụng lúc trả lời</summary>
        [Required(AllowEmptyStrings = true), MaxLength(4000)]
        public string Content { get; set; } = "";

        public bool IsActive { get; set; } = true;
        public int DisplayOrder { get; set; }

        /// <summary>Mã nội dung có sẵn của hệ thống (AiKnowledge.Defaults); null = Admin tự thêm</summary>
        [MaxLength(50)]
        public string? DefaultKey { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
