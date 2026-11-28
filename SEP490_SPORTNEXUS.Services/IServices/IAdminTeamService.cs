using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IAdminTeamService
    {
        Task<ApiResponse<PagedResponse<AdminTeamListItemResponse>?>> GetTeamsAsync(AdminTeamFilterRequest filter);
        Task<ApiResponse<AdminTeamDetailResponse?>> GetTeamDetailAsync(Guid teamId);
        Task<ApiResponse<AdminTeamStatisticsResponse?>> GetStatisticsAsync();
        Task<ApiResponse<AdminTeamDetailResponse?>> LockTeamAsync(Guid adminId, Guid teamId, LockTeamRequest request);
        Task<ApiResponse<AdminTeamDetailResponse?>> UnlockTeamAsync(Guid teamId, Guid? adminId = null);
        Task<ApiResponse<object?>> DisbandTeamAsync(Guid teamId, AdminDisbandTeamRequest? request, Guid? adminId = null);
    }
}
