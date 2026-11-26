using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IAiAssistantService
    {
        Task<ApiResponse<AiSessionResponse?>> CreateSessionAsync(Guid userId);
        /// <summary>page / pageSize null = trả hết (như cũ)</summary>
        Task<ApiResponse<List<AiSessionResponse>?>> GetSessionsAsync(Guid userId, int? page = null, int? pageSize = null);
        /// <summary>before = id tin nhắn: chỉ lấy các tin cũ hơn tin đó; limit = số tin tối đa (lấy các tin gần nhất). Cả 2 null = trả hết (như cũ)</summary>
        Task<ApiResponse<List<AiMessageResponse>?>> GetMessagesAsync(Guid userId, Guid sessionId, Guid? before = null, int? limit = null);
        Task<ApiResponse<object?>> DeleteSessionAsync(Guid userId, Guid sessionId);
        /// <summary>sessionId = null: tạo phiên mới</summary>
        Task<ApiResponse<AiChatResponse?>> ChatAsync(Guid userId, Guid? sessionId, AiChatRequest request);
        /// <summary>Người dùng xác nhận đặt 1 ca trong danh sách AI vừa gợi ý (AI không tự đặt / trừ tiền)</summary>
        Task<ApiResponse<object?>> ConfirmBookingAsync(Guid userId, Guid messageId, AiConfirmBookingRequest request);
        Task<ApiResponse<object?>> ConfirmLfgAsync(Guid userId, Guid messageId, AiConfirmLfgRequest request);
    }
}
