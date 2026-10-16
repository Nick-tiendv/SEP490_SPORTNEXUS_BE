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
        Task<ApiResponse<WalletTransactionPageResponse?>> GetMyTransactionsAsync(Guid userId, int page, int pageSize);
    }
}

