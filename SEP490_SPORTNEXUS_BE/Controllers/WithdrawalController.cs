using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Chủ sân / người chơi đã eKYC lưu tài khoản ngân hàng, rút tiền từ ví (Admin duyệt thủ công)</summary>
    [Route("api/v1/wallet")]
    [ApiController]
    [Authorize(Roles = "Owner,Player")]
    public class WithdrawalController : ControllerBase
    {
        private readonly IWithdrawalService _service;
        public WithdrawalController(IWithdrawalService service) { _service = service; }

        private bool TryGetUserId(out Guid id) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out id);

        [HttpGet("bank-account")]
        public async Task<IActionResult> GetBankAccount()
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.GetBankAccountAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Lưu tài khoản ngân hàng nhận tiền (số tài khoản 6-20 chữ số; tên chủ tài khoản được viết hoa)</summary>
        [HttpPut("bank-account")]
        public async Task<IActionResult> UpdateBankAccount([FromBody] BankAccountRequest request)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.UpdateBankAccountAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Gửi yêu cầu rút tiền về tài khoản đã lưu: chủ sân tối thiểu 50.000 Điểm, không phí; người chơi phải đã eKYC, tối thiểu 200.000 Điểm,
        /// phí 5.000 Điểm (thực nhận = Amount - Fee). Không rút khi ví âm, mỗi lúc chỉ 1 yêu cầu chờ xử lý.
        /// Tiền bị giữ tạm ngay tới khi Admin xác nhận đã chuyển hoặc từ chối / hủy (trả lại đủ, gồm cả phí)
        /// </summary>
        [HttpPost("withdrawals")]
        public async Task<IActionResult> Create([FromBody] CreateWithdrawalRequest request)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.CreateAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Mức rút tối thiểu, phí, số dư và lý do chưa rút được (blockedCode / blockedReason, null = rút được)</summary>
        [HttpGet("withdrawals/config")]
        public async Task<IActionResult> GetConfig()
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.GetConfigAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("withdrawals")]
        public async Task<IActionResult> GetMine([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.GetMineAsync(userId, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Hủy yêu cầu rút tiền đang chờ xử lý (tiền trả lại ví)</summary>
        [HttpPost("withdrawals/{id:guid}/cancel")]
        public async Task<IActionResult> Cancel(Guid id)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.CancelAsync(userId, id);
            return StatusCode(res.StatusCode, res);
        }
    }
}
