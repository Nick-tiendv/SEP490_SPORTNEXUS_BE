using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Seed dữ liệu doanh thu lịch sử (2025 + các quý đã qua của năm nay) cho cơ sở demo; chạy lại không tạo trùng</summary>
    public interface IDemoRevenueSeedService
    {
        Task<ApiResponse<SeedRevenueHistoryResponse?>> SeedAsync(SeedRevenueHistoryRequest request, DateTimeOffset now);
    }
}
