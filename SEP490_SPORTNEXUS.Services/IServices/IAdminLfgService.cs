using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IAdminLfgService
    {
        Task<ApiResponse<PagedResponse<AdminLfgListItemResponse>?>> GetCardsAsync(AdminLfgFilterRequest filter);
        Task<ApiResponse<AdminLfgDetailResponse?>> GetCardDetailAsync(Guid cardId);
        Task<ApiResponse<AdminLfgStatisticsResponse?>> GetStatisticsAsync();
        Task<ApiResponse<object?>> CancelCardAsync(Guid adminId, Guid cardId, AdminCancelLfgRequest request);
    }
}
