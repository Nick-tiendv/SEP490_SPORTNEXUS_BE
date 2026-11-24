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
        Task<ApiResponse<List<AiSessionResponse>?>> GetSessionsAsync(Guid userId);
        Task<ApiResponse<List<AiMessageResponse>?>> GetMessagesAsync(Guid userId, Guid sessionId);
        Task<ApiResponse<object?>> DeleteSessionAsync(Guid userId, Guid sessionId);
        /// <summary>sessionId = null: tạo phiên mới</summary>
        Task<ApiResponse<AiChatResponse?>> ChatAsync(Guid userId, Guid? sessionId, AiChatRequest request);
        /// <summary>Người dùng xác nhận đặt 1 ca trong danh sách AI vừa gợi ý (AI không tự đặt / trừ tiền)</summary>
        Task<ApiResponse<object?>> ConfirmBookingAsync(Guid userId, Guid messageId, Guid courtSlotId);
        Task<ApiResponse<object?>> ConfirmLfgAsync(Guid userId, Guid messageId, AiConfirmLfgRequest request);
    }
}
