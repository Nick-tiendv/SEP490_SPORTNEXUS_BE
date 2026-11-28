using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IAdminFairPlayService
    {
        Task<ApiResponse<PagedResponse<FairPlayUserItemResponse>?>> GetUsersAsync(string? keyword, decimal? maxScore, bool? claimBlocked, string? sortBy, int page, int pageSize);
        Task<ApiResponse<FairPlayUserDetailResponse?>> GetUserDetailAsync(Guid userId);
        Task<ApiResponse<PagedResponse<FairPlayRatingItemResponse>?>> GetRatingsAsync(Guid? userId, int? maxStars, bool? hidden, int page, int pageSize);
        Task<ApiResponse<FairPlayUserDetailResponse?>> AdjustAsync(Guid adminId, Guid userId, AdjustFairPlayRequest request);
        Task<ApiResponse<FairPlayRatingItemResponse?>> SetRatingHiddenAsync(Guid adminId, Guid ratingId, bool hidden, string? reason);
        Task<ApiResponse<FairPlayUserDetailResponse?>> SetClaimBanAsync(Guid adminId, Guid userId, bool ban, ClaimBanRequest? request);
        Task<ApiResponse<FairPlayStatisticsResponse?>> GetStatisticsAsync();
        Task<ApiResponse<FairPlaySettingsRequest?>> GetSettingsAsync();
        Task<ApiResponse<FairPlaySettingsRequest?>> UpdateSettingsAsync(Guid adminId, FairPlaySettingsRequest request);
    }

    public interface IAdminTournamentService
    {
        Task<ApiResponse<PagedResponse<AdminTournamentItemResponse>?>> GetTournamentsAsync(string? keyword, string? status, Guid? facilityId, Guid? ownerId, bool? isLocked, int page, int pageSize, string? approvalStatus = null, bool? awaitingSettlement = null);
        Task<ApiResponse<AdminTournamentStatisticsResponse?>> GetStatisticsAsync();
        Task<ApiResponse<AdminTournamentItemResponse?>> SetLockAsync(Guid adminId, Guid tournamentId, bool locked, string? reason);
        Task<ApiResponse<AdminTournamentItemResponse?>> ReviewRequestAsync(Guid adminId, Guid tournamentId, bool approve, string? reason);
    }

    public interface IAdminDashboardService
    {
        Task<ApiResponse<AdminDashboardResponse?>> GetOverviewAsync(DateTime? fromDate, DateTime? toDate);
        /// <summary>Doanh thu nền tảng theo kỳ, có so sánh kỳ liền trước / cùng kỳ năm trước</summary>
        Task<ApiResponse<RevenueStatsResponse?>> GetRevenueStatsAsync(RevenueStatsRequest request);
        /// <summary>Doanh thu nền tảng Quý này (đầu quý tới hôm nay) so với cùng số ngày của Quý trước</summary>
        Task<ApiResponse<QuarterComparisonResponse?>> GetQuarterComparisonAsync();
        /// <summary>Cơ sở đang hoạt động có doanh thu / tỷ lệ lấp đầy thấp nhất trong 'days' ngày gần nhất</summary>
        Task<ApiResponse<LowRevenueFacilitiesResponse?>> GetLowRevenueFacilitiesAsync(int days, int limit);
    }
}
