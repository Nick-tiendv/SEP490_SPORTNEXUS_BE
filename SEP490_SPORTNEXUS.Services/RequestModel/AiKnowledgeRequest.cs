namespace SEP490_SPORTNEXUS_BE.Services.RequestModel
{
    /// <summary>Admin thêm / sửa nội dung của trợ lý AI</summary>
    public class AiKnowledgeEntryRequest
    {
        /// <summary>KNOWLEDGE | ANSWER | SUGGESTION (chỉ khi thêm; GREETING có sẵn, chỉ sửa)</summary>
        public string? Kind { get; set; }
        /// <summary>Chủ đề, câu hỏi mẫu hoặc câu gợi ý (tối đa 255 ký tự)</summary>
        public string? Title { get; set; }
        /// <summary>Nội dung (tối đa 4000 ký tự), dùng được {{TênBiến}}. SUGGESTION không cần</summary>
        public string? Content { get; set; }
        /// <summary>Bỏ trống: thêm mới = bật, sửa = giữ nguyên</summary>
        public bool? IsActive { get; set; }
        /// <summary>Bỏ trống: thêm mới = xếp cuối, sửa = giữ nguyên</summary>
        public int? DisplayOrder { get; set; }
    }

    public class AiTestRequest
    {
        public string? Message { get; set; }
    }

    public class AiQuestionReviewRequest
    {
        /// <summary>true = đã xử lý, false = đưa lại vào danh sách cần xem</summary>
        public bool Reviewed { get; set; } = true;
    }

    public class AiFeedbackRequest
    {
        /// <summary>LIKE | DISLIKE; null hoặc "" = bỏ đánh giá</summary>
        public string? Feedback { get; set; }
    }
}
