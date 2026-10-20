using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IWalletService
    {
        Task<ApiResponse<WalletResponse?>> GetMyWalletAsync(Guid userId);
        Task<ApiResponse<object?>> DepositAsync(Guid userId, DepositRequest request);
        Task<ApiResponse<object?>> GetDepositAsync(Guid userId, string orderCode);
        Task<ApiResponse<object?>> CancelDepositAsync(Guid userId, string orderCode);
        Task<int> ExpirePendingDepositsAsync(DateTimeOffset now, System.Threading.CancellationToken ct = default);
        Task<ApiResponse<WalletTransactionResponse?>> GetMyTransactionAsync(Guid userId, Guid transactionId);
        Task<ApiResponse<WalletTransactionPageResponse?>> GetMyTransactionsAsync(Guid userId, WalletTransactionFilterRequest filter);
        /// <summary>Thu nhập của chủ sân: tiền đặt sân đang giữ / đã nhận, phí hủy, phí giải, tiền thưởng đã trả</summary>
        Task<ApiResponse<OwnerEarningsResponse?>> GetOwnerEarningsAsync(Guid ownerId, DateTime? from, DateTime? to);
    }
}

