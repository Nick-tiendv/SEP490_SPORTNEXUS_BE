using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Rút tiền về ngân hàng (duyệt thủ công)</summary>
    public interface IWithdrawalService
    {
        Task<ApiResponse<BankAccountResponse?>> GetBankAccountAsync(Guid userId);
        Task<ApiResponse<WithdrawalConfigResponse?>> GetConfigAsync(Guid userId);
        Task<ApiResponse<BankAccountResponse?>> UpdateBankAccountAsync(Guid userId, BankAccountRequest request);
        Task<ApiResponse<WithdrawalResponse?>> CreateAsync(Guid userId, CreateWithdrawalRequest request);
        Task<ApiResponse<PagedResponse<WithdrawalResponse>?>> GetMineAsync(Guid userId, int page, int pageSize);
        Task<ApiResponse<WithdrawalResponse?>> CancelAsync(Guid userId, Guid withdrawalId);
        Task<ApiResponse<PagedResponse<WithdrawalResponse>?>> GetAllAsync(AdminWithdrawalFilterRequest filter);
        Task<ApiResponse<WithdrawalResponse?>> CompleteAsync(Guid adminId, Guid withdrawalId, CompleteWithdrawalRequest request);
        Task<ApiResponse<WithdrawalResponse?>> RejectAsync(Guid adminId, Guid withdrawalId, RejectWithdrawalRequest request);
    }
}
