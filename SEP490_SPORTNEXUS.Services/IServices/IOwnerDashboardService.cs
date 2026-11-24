using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IOwnerDashboardService
    {
        /// <summary>Doanh thu, số đơn, tỷ lệ lấp đầy, khung giờ đông khách... của 1 hoặc tất cả cơ sở của chủ sân</summary>
        Task<ApiResponse<OwnerDashboardResponse?>> GetDashboardAsync(Guid ownerId, OwnerDashboardRequest request);
        /// <summary>Doanh thu thực nhận theo kỳ, có so sánh kỳ liền trước / cùng kỳ năm trước</summary>
        Task<ApiResponse<RevenueStatsResponse?>> GetRevenueStatsAsync(Guid ownerId, RevenueStatsRequest request);
        /// <summary>Doanh thu từng sân con (cùng cách tính với RevenueByCourt của dashboard) để vẽ biểu đồ</summary>
        Task<ApiResponse<List<CourtRevenueItem>?>> GetRevenueByCourtAsync(Guid ownerId, OwnerDashboardRequest request);
    }
}
