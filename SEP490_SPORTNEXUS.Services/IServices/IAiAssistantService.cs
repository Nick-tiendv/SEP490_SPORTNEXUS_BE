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
        /// <summary>Lời chào, câu gợi ý và trạng thái bật / tắt cho màn chat</summary>
        Task<ApiResponse<AiConfigResponse>> GetConfigAsync();
        /// <summary>Người dùng chấm câu trả lời của trợ lý: LIKE | DISLIKE, trống = bỏ chấm</summary>
        Task<ApiResponse<object?>> SetFeedbackAsync(Guid userId, Guid messageId, string? feedback);
        /// <summary>Admin hỏi thử với nội dung đang bật (không lưu, không tìm sân / kèo / giải)</summary>
        Task<ApiResponse<AiTestResponse?>> TestAsync(string? message);
        Task<ApiResponse<object?>> ConfirmLfgAsync(Guid userId, Guid messageId, AiConfirmLfgRequest request);
    }
}
