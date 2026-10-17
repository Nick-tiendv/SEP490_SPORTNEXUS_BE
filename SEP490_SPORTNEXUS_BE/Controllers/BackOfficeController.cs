using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System.IO;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/payments")]
    [ApiController]
    public class PaymentController : ControllerBase
    {
        private readonly IPaymentService _service;
        public PaymentController(IPaymentService service) { _service = service; }

        /// <summary>
        /// Webhook PayOS (đăng ký URL này trong trang quản lý PayOS). Kiểm tra chữ ký, cộng tiền vào ví khi chuyển khoản thành công
        /// </summary>
        [HttpPost("payos/webhook")]
        [AllowAnonymous]
        public async Task<IActionResult> PayOsWebhook()
        {
            using var reader = new StreamReader(Request.Body);
            var raw = await reader.ReadToEndAsync();
            var res = await _service.ProcessPayOsWebhookAsync(raw);
            return StatusCode(res.StatusCode, res);
        }
    }
}
