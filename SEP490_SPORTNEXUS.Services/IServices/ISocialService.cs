using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface ILfgService
    {
        Task<ApiResponse<PagedResponse<LfgCardSummaryResponse>?>> SearchAsync(LfgSearchRequest request, Guid? viewerId = null);
        Task<ApiResponse<List<LfgRecommendationResponse>?>> GetRecommendedAsync(Guid userId, int limit = 20);
        Task<ApiResponse<LfgCardDetailResponse?>> GetDetailAsync(Guid cardId, Guid? currentUserId);
        Task<ApiResponse<IEnumerable<LfgCardSummaryResponse>>> GetMyCardsAsync(Guid hostId, string? status);
        Task<ApiResponse<IEnumerable<LfgJoinedCardResponse>>> GetJoinedCardsAsync(Guid userId, string? status, string? sort = null);
        Task<ApiResponse<LfgCardDetailResponse?>> CreateAsync(Guid hostId, CreateLfgRequest request);
        Task<ApiResponse<LfgCardDetailResponse?>> UpdateAsync(Guid hostId, Guid cardId, UpdateLfgRequest request);
        Task<ApiResponse<object?>> CancelAsync(Guid hostId, Guid cardId, CancelLfgRequest? request);
        Task<ApiResponse<object?>> ClaimSlotAsync(Guid userId, Guid cardId, ClaimLfgRequest? request = null);
        Task<ApiResponse<object?>> AcceptInvitationAsync(Guid userId, Guid cardId);
        Task<ApiResponse<object?>> DeclineInvitationAsync(Guid userId, Guid cardId);
        Task<ApiResponse<object?>> RemoveGroupMemberAsync(Guid leaderId, Guid cardId, Guid friendId);
        Task<ApiResponse<object?>> ApproveAsync(Guid hostId, Guid cardId, Guid userId);
        Task<ApiResponse<object?>> RejectAsync(Guid hostId, Guid cardId, Guid userId);
        Task<ApiResponse<object?>> LeaveAsync(Guid userId, Guid cardId, string? reason = null);
        ApiResponse<IReadOnlyList<string>> GetCancelReasons();
        Task<ApiResponse<LfgCancelRequestResponse?>> CreateCancelRequestAsync(Guid hostId, Guid cardId, CreateLfgCancelRequest request);
        Task<ApiResponse<LfgCancelRequestResponse?>> GetCancelRequestAsync(Guid userId, Guid cardId);
        Task<ApiResponse<LfgCancelRequestResponse?>> VoteCancelRequestAsync(Guid userId, Guid cardId, Guid requestId, LfgCancelVoteRequest request);
        Task<int> ExpireCancelRequestsAsync(DateTimeOffset now, System.Threading.CancellationToken ct = default);
        Task<ApiResponse<object?>> RemoveParticipantAsync(Guid hostId, Guid cardId, Guid userId);
        Task<ApiResponse<LfgQrTicketResponse?>> GetQrTicketAsync(Guid userId, Guid cardId);
    }

    public interface ICommunityService
    {
        Task<ApiResponse<PagedResponse<PostResponse>?>> GetFeedAsync(CommunityFeedRequest request, Guid? currentUserId);
        Task<ApiResponse<PostResponse?>> GetPostAsync(Guid postId, Guid? currentUserId);
        Task<ApiResponse<PostResponse?>> CreatePostAsync(Guid authorId, CreatePostRequest request);
        Task<ApiResponse<PostResponse?>> UpdatePostAsync(Guid userId, Guid postId, UpdatePostRequest request);
        Task<ApiResponse<object?>> DeletePostAsync(Guid userId, Guid postId);
        Task<ApiResponse<UploadImageResponse?>> UploadImageAsync(Guid userId, System.IO.Stream stream, string fileName, string contentType, long length);
        Task<ApiResponse<object?>> LikeAsync(Guid userId, Guid postId);
        Task<ApiResponse<object?>> UnlikeAsync(Guid userId, Guid postId);
        Task<ApiResponse<PagedResponse<CommentResponse>?>> GetCommentsAsync(Guid postId, Guid? currentUserId, int page, int pageSize);
        Task<ApiResponse<CommentResponse?>> CreateCommentAsync(Guid userId, Guid postId, CreateCommentRequest request);
        Task<ApiResponse<CommentResponse?>> UpdateCommentAsync(Guid userId, Guid commentId, UpdateCommentRequest request);
        /// <summary>targetType: POST | COMMENT</summary>
        Task<ApiResponse<List<ContentEditResponse>?>> GetEditHistoryAsync(string targetType, Guid targetId, Guid? currentUserId);
        Task<ApiResponse<object?>> DeleteCommentAsync(Guid userId, Guid commentId);
    }
}