using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Admin quản lý ví và dòng tiền toàn hệ thống</summary>
    public interface IAdminWalletService
    {
        Task<ApiResponse<PagedResponse<AdminWalletListItemResponse>?>> GetWalletsAsync(AdminWalletFilterRequest filter);
        Task<ApiResponse<AdminWalletDetailResponse?>> GetWalletDetailAsync(Guid userId);
        Task<ApiResponse<PagedResponse<AdminWalletTransactionResponse>?>> GetTransactionsAsync(AdminWalletTransactionFilterRequest filter);
        Task<ApiResponse<WalletResponse?>> AdjustBalanceAsync(Guid adminId, Guid userId, AdjustWalletRequest request);
        Task<ApiResponse<AdminCashFlowStatisticsResponse?>> GetStatisticsAsync(DateTime? from, DateTime? to);
        /// <summary>Chạy ngay việc chuyển tiền đặt sân đến hạn cho chủ sân (bình thường worker chạy định kỳ)</summary>
        /// <summary>adminId: Admin bấm chạy tay, ghi AuditLogs RUN_SETTLEMENT</summary>
        Task<ApiResponse<object?>> RunSettlementAsync(Guid? adminId = null);
        Task<ApiResponse<CommissionSettingResponse?>> GetCommissionAsync();
        Task<ApiResponse<CommissionSettingResponse?>> UpdateCommissionAsync(Guid adminId, CommissionSettingRequest request);
    }
}
