using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IPaymentService
    {
        /// <summary>
        /// PayOS gọi khi người dùng chuyển khoản xong: kiểm tra chữ ký, đánh dấu giao dịch nạp tiền thành công và cộng ví.
        /// Gọi lặp nhiều lần cũng chỉ cộng 1 lần
        /// </summary>
        Task<ApiResponse<object?>> ProcessPayOsWebhookAsync(string rawBody);
    }
}
