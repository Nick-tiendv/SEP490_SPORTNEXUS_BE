using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IWalletService
    {
        Task<ApiResponse<WalletResponse?>> GetMyWalletAsync(Guid userId);
        Task<ApiResponse<WalletResponse?>> DepositAsync(Guid userId, DepositRequest request);
        Task<ApiResponse<WalletTransactionPageResponse?>> GetMyTransactionsAsync(Guid userId, WalletTransactionFilterRequest filter);
        /// <summary>Thu nhập của chủ sân: tiền đặt sân đang giữ / đã nhận, phí hủy, phí giải, tiền thưởng đã trả</summary>
        Task<ApiResponse<OwnerEarningsResponse?>> GetOwnerEarningsAsync(Guid ownerId, DateTime? from, DateTime? to);
    }
}

