using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Admin quản lý nội dung trợ lý AI, câu hỏi cần xem lại và thống kê</summary>
    public interface IAiKnowledgeService
    {
        /// <summary>Ghi nội dung có sẵn còn thiếu vào DB, trả số nội dung vừa thêm (gọi lúc khởi động)</summary>
        Task<int> EnsureDefaultsAsync();
        Task<ApiResponse<List<AiKnowledgeEntryResponse>>> GetEntriesAsync(string? kind);
        Task<ApiResponse<AiKnowledgeEntryResponse?>> CreateEntryAsync(Guid adminId, AiKnowledgeEntryRequest? request);
        Task<ApiResponse<AiKnowledgeEntryResponse?>> UpdateEntryAsync(Guid adminId, Guid id, AiKnowledgeEntryRequest? request);
        Task<ApiResponse<object?>> DeleteEntryAsync(Guid adminId, Guid id);
        ApiResponse<List<AiPlaceholderResponse>> GetPlaceholders();

        /// <summary>type: UNANSWERED | DISLIKED, bỏ trống = cả 2; reviewed = false: chưa xử lý</summary>
        Task<ApiResponse<PagedResponse<AiQuestionResponse>?>> GetQuestionsAsync(string? type, bool reviewed, int page = 1, int pageSize = 20);
        Task<ApiResponse<object?>> ReviewQuestionAsync(Guid messageId, bool reviewed);
        /// <summary>Bỏ trống = 30 ngày gần nhất</summary>
        Task<ApiResponse<AiStatsResponse?>> GetStatsAsync(DateTime? from, DateTime? to);
    }
}
