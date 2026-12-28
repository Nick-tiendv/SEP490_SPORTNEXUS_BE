using System;
using System.Collections.Generic;

namespace SEP490_SPORTNEXUS_BE.Services.ResponseModel
{
    /// <summary>Những gì màn chat cần trước khi người dùng hỏi</summary>
    public class AiConfigResponse
    {
        /// <summary>false = ẩn hoặc khóa ô chat (Admin tắt trợ lý hoặc server chưa cấu hình Gemini)</summary>
        public bool Enabled { get; set; }
        /// <summary>null = Admin tắt lời chào</summary>
        public string? Greeting { get; set; }
        public List<string> Suggestions { get; set; } = new();
        public int MaxMessageLength { get; set; }
        public int MessagesPerMinute { get; set; }
    }

    public class AiKnowledgeEntryResponse
    {
        public Guid Id { get; set; }
        /// <summary>KNOWLEDGE | ANSWER | GREETING | SUGGESTION</summary>
        public string Kind { get; set; } = null!;
        public string Title { get; set; } = null!;
        /// <summary>Chữ Admin nhập, còn nguyên {{TênBiến}}</summary>
        public string Content { get; set; } = null!;
        /// <summary>Nội dung sau khi thay biến bằng giá trị hiện tại</summary>
        public string RenderedContent { get; set; } = null!;
        public bool IsActive { get; set; }
        public int DisplayOrder { get; set; }
        /// <summary>Nội dung có sẵn của hệ thống: chữ gốc để FE làm nút "Khôi phục mặc định"; null = Admin tự thêm</summary>
        public string? DefaultTitle { get; set; }
        public string? DefaultContent { get; set; }
        /// <summary>ANSWER: số lần đã dùng để trả lời</summary>
        public int UsedCount { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
    }

    public class AiPlaceholderResponse
    {
        /// <summary>Chèn vào nội dung dạng {{name}}</summary>
        public string Name { get; set; } = null!;
        public string Label { get; set; } = null!;
        public string Unit { get; set; } = null!;
        public string Value { get; set; } = null!;
    }

    /// <summary>Kết quả hỏi thử của Admin (không lưu, không tìm sân / kèo / giải)</summary>
    public class AiTestResponse
    {
        /// <summary>Câu người dùng sẽ thấy; với câu tìm sân / kèo / giải là câu dẫn trước danh sách kết quả</summary>
        public string Reply { get; set; } = null!;
        public string Intent { get; set; } = null!;
        /// <summary>Câu trả lời soạn sẵn đã được dùng; null = AI tự viết</summary>
        public Guid? AnswerEntryId { get; set; }
        public string? AnswerTitle { get; set; }
        /// <summary>true = AI báo không có thông tin để trả lời</summary>
        public bool IsUnanswered { get; set; }
    }

    /// <summary>Câu hỏi trợ lý chưa trả lời được hoặc bị người dùng chê. Không kèm người hỏi</summary>
    public class AiQuestionResponse
    {
        /// <summary>Id tin trả lời, dùng khi đánh dấu đã xử lý</summary>
        public Guid MessageId { get; set; }
        /// <summary>Câu hỏi, đã bỏ link, email, số điện thoại</summary>
        public string Question { get; set; } = null!;
        public string Answer { get; set; } = null!;
        public bool IsUnanswered { get; set; }
        /// <summary>LIKE | DISLIKE | null</summary>
        public string? Feedback { get; set; }
        /// <summary>null = chưa xử lý</summary>
        public DateTimeOffset? ReviewedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
    }

    public class AiStatsResponse
    {
        /// <summary>Khoảng thống kê (yyyy-MM-dd, giờ Việt Nam, tính cả 2 ngày đầu cuối)</summary>
        public string From { get; set; } = null!;
        public string To { get; set; } = null!;
        public int Questions { get; set; }
        public int Users { get; set; }
        /// <summary>Số câu dùng câu trả lời soạn sẵn</summary>
        public int FixedAnswers { get; set; }
        public int Unanswered { get; set; }
        public int Likes { get; set; }
        public int Dislikes { get; set; }
        /// <summary>Số câu chưa trả lời được / bị chê đang chờ xem (mọi thời gian)</summary>
        public int PendingReview { get; set; }
        public List<AiIntentCountResponse> Intents { get; set; } = new();
    }

    public class AiIntentCountResponse
    {
        public string Intent { get; set; } = null!;
        public int Count { get; set; }
    }
}
