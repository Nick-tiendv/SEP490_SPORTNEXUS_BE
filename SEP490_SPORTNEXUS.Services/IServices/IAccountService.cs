using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Text;
using static SEP490_SPORTNEXUS_BE.Services.RequestModel.AccountRequest;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IAccountService
    {
        Task<ApiResponse<IEnumerable<AccountReponse>>> GetAllAsync(AccountFilterRequest? filter = null);
        Task<ApiResponse<PagedResponse<AccountReponse>?>> GetPagedAsync(AccountFilterRequest filter);
        Task<ApiResponse<AccountReponse?>> GetByIdAsync(Guid id);
        Task<ApiResponse<IEnumerable<AccountReponse>>> GetByPhoneAsync(string phone);
        Task<ApiResponse<AccountLookupResponse?>> LookupByPhoneAsync(string phone, Guid? requesterId = null);
        Task<ApiResponse<AccountReponse?>> CreateAsync(CreateAccountRequest request);
        Task<ApiResponse<AccountReponse?>> UpdateAsync(Guid id, UpdateAccountRequest request, Guid? adminId = null);
        Task<ApiResponse<object?>> DeleteAsync(Guid id);
        Task<ApiResponse<AccountReponse?>> ToggleStatusAsync(Guid id, Guid? adminId = null, string? reason = null);
    }
}
