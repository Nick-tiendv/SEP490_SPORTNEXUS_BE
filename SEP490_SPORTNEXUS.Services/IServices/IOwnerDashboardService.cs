using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IOwnerDashboardService
    {
        /// <summary>Doanh thu, số đơn, tỷ lệ lấp đầy, khung giờ đông khách... của 1 hoặc tất cả cơ sở của chủ sân</summary>
        Task<ApiResponse<OwnerDashboardResponse?>> GetDashboardAsync(Guid ownerId, OwnerDashboardRequest request);
    }
}
