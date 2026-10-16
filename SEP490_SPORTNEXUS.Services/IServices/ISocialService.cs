using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface ILfgService
    {
        Task<ApiResponse<PagedResponse<LfgCardSummaryResponse>?>> SearchAsync(LfgSearchRequest request);
        Task<ApiResponse<LfgCardDetailResponse?>> GetDetailAsync(Guid cardId, Guid? currentUserId);
        Task<ApiResponse<IEnumerable<LfgCardSummaryResponse>>> GetMyCardsAsync(Guid hostId, string? status);
        Task<ApiResponse<IEnumerable<LfgJoinedCardResponse>>> GetJoinedCardsAsync(Guid userId, string? status);
        Task<ApiResponse<LfgCardDetailResponse?>> CreateAsync(Guid hostId, CreateLfgRequest request);
        Task<ApiResponse<LfgCardDetailResponse?>> UpdateAsync(Guid hostId, Guid cardId, UpdateLfgRequest request);
        Task<ApiResponse<object?>> CancelAsync(Guid hostId, Guid cardId, CancelLfgRequest? request);
        Task<ApiResponse<object?>> ClaimSlotAsync(Guid userId, Guid cardId);
        Task<ApiResponse<object?>> ApproveAsync(Guid hostId, Guid cardId, Guid userId);
        Task<ApiResponse<object?>> RejectAsync(Guid hostId, Guid cardId, Guid userId);
        Task<ApiResponse<object?>> LeaveAsync(Guid userId, Guid cardId);
        Task<ApiResponse<object?>> RemoveParticipantAsync(Guid hostId, Guid cardId, Guid userId);
        Task<ApiResponse<LfgQrTicketResponse?>> GetQrTicketAsync(Guid userId, Guid cardId);
    }

    public interface ICommunityService
    {
        Task<ApiResponse<object?>> CreatePostAsync(Guid authorId, string content, List<string> mediaUrls);
        Task<ApiResponse<object?>> CommentOnPostAsync(Guid userId, Guid postId, string content);
    }
}