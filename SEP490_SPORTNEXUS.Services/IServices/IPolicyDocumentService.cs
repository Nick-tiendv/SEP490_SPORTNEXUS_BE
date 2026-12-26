using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IPolicyDocumentService
    {
        Task<ApiResponse<List<PolicyDocumentResponse>>> GetAllAsync();
        Task<ApiResponse<PolicyDocumentResponse?>> CreateAsync(Guid adminId, PolicyDocumentRequest? request);
        Task<ApiResponse<PolicyDocumentResponse?>> UpdateAsync(Guid adminId, Guid id, PolicyDocumentRequest? request);
        Task<ApiResponse<object?>> DeleteAsync(Guid adminId, Guid id);
    }
}
