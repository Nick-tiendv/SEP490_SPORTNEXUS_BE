using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Admin xử lý yêu cầu rút tiền: chuyển khoản thủ công rồi xác nhận, hoặc từ chối kèm lý do</summary>
    [Route("api/v1/admin/withdrawals")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminWithdrawalController : ControllerBase
    {
        private readonly IWithdrawalService _service;
        public AdminWithdrawalController(IWithdrawalService service) { _service = service; }

        /// <summary>Danh sách yêu cầu rút (đang chờ lên trước). Lọc: status, keyword, userId</summary>
        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] AdminWithdrawalFilterRequest filter)
        {
            var res = await _service.GetAllAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xác nhận đã chuyển khoản (bắt buộc mã giao dịch ngân hàng)</summary>
        [HttpPatch("{id:guid}/complete")]
        public async Task<IActionResult> Complete(Guid id, [FromBody] CompleteWithdrawalRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var res = await _service.CompleteAsync(adminId, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chuyển tiền tự động qua PayOS chi hộ: 200 = đã có kết quả, 202 = đang chờ PayOS (yêu cầu ở trạng thái PROCESSING)</summary>
        [HttpPost("{id:guid}/payout")]
        public async Task<IActionResult> Payout(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var res = await _service.PayoutAsync(adminId, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Từ chối kèm lý do, tiền trả lại ví người rút</summary>
        [HttpPatch("{id:guid}/reject")]
        public async Task<IActionResult> Reject(Guid id, [FromBody] RejectWithdrawalRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var res = await _service.RejectAsync(adminId, id, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
