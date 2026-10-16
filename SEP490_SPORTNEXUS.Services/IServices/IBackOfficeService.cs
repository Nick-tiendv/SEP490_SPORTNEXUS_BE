using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IPaymentService
    {
        Task<ApiResponse<object?>> ProcessWebhookAsync(string gateway, string signature, string rawPayload);
    }
}
