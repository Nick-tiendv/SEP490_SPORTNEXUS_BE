using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IOwnerFacilityReviewService
    {
        Task<ApiResponse<PagedResponse<MyFacilityReviewResponse>?>> GetReviewsAsync(Guid ownerId, OwnerReviewFilterRequest filter);
        Task<ApiResponse<OwnerReviewStatisticsResponse?>> GetStatisticsAsync(Guid ownerId, Guid? facilityId);
        Task<ApiResponse<MyFacilityReviewResponse?>> ReplyAsync(Guid ownerId, Guid reviewId, ReplyFacilityReviewRequest request);
        Task<ApiResponse<MyFacilityReviewResponse?>> UpdateReplyAsync(Guid ownerId, Guid reviewId, ReplyFacilityReviewRequest request);
        Task<ApiResponse<object?>> DeleteReplyAsync(Guid ownerId, Guid reviewId);
    }
}
