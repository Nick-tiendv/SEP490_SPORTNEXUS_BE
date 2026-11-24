using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Đối soát ví: so số dư với sổ giao dịch và tiền tạm giữ với các khoản đang giữ thật. Chỉ đọc</summary>
    public interface IWalletReconciliationService
    {
        Task<ApiResponse<WalletReconciliationResponse?>> ReconcileAsync(Guid? userId, bool includeAll);
    }
}
