using SEP490_SPORTNEXUS_BE.Repositories.Abstraction;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.AiAssistant
{
    public class AiPromptLog : Entity<Guid>
    {
        public Guid SessionId { get; set; }
        [ForeignKey(nameof(SessionId))]
        public AiChatSession Session { get; set; } = null!;

        [Required]
        [MaxLength(10)]
        public string Sender { get; set; } = null!; // USER or BOT

        [Required]
        public string Message { get; set; } = null!;

        [Column(TypeName = "jsonb")]
        public string? IntentExtracted { get; set; }

        public const string Like = "LIKE";
        public const string Dislike = "DISLIKE";

        /// <summary>Tin BOT: AI báo không có thông tin để trả lời câu hỏi về ứng dụng</summary>
        public bool IsUnanswered { get; set; }

        /// <summary>Tin BOT: câu trả lời soạn sẵn đã dùng (AiKnowledgeEntry loại ANSWER)</summary>
        public Guid? AnswerEntryId { get; set; }

        /// <summary>Tin BOT: người dùng chấm LIKE | DISLIKE, null = chưa chấm</summary>
        [MaxLength(10)]
        public string? Feedback { get; set; }

        /// <summary>Tin BOT chưa trả lời được / bị chê: lúc Admin đánh dấu đã xử lý</summary>
        public DateTimeOffset? ReviewedAt { get; set; }

        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}