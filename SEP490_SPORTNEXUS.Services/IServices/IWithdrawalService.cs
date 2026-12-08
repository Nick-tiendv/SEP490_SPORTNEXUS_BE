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
        /// <summary>Admin duyệt và chuyển tiền tự động qua PayOS chi hộ</summary>
        Task<ApiResponse<WithdrawalResponse?>> PayoutAsync(Guid adminId, Guid withdrawalId);
        /// <summary>Job: hỏi PayOS kết quả lệnh chi đang PROCESSING và chốt yêu cầu</summary>
        Task<int> ProcessPayoutsAsync(DateTimeOffset now, System.Threading.CancellationToken ct = default);
    }
}
