using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IFairPlayService
    {
        Task<ApiResponse<FairPlayHistoryResponse?>> GetMyHistoryAsync(Guid userId, int page, int pageSize);
        Task<ApiResponse<List<PendingRatingResponse>>> GetPendingRatingsAsync(Guid userId);
        Task<ApiResponse<PagedResponse<MyGivenRatingResponse>?>> GetMyGivenRatingsAsync(Guid userId, int page, int pageSize);
        /// <summary>Job: nhắc đánh giá, phạt không đến, chốt điểm theo đánh giá, tự hồi điểm</summary>
        Task<int> ProcessDueAsync(DateTimeOffset now, CancellationToken ct = default);
    }
}
