using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/wallet")]
    [ApiController]
    [Authorize]
    public class WalletController : ControllerBase
    {
        private readonly IWalletService _service;
        public WalletController(IWalletService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> GetMyWallet()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetMyWalletAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("deposit")]
        public async Task<IActionResult> Deposit([FromBody] DepositRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.DepositAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lịch sử giao dịch của tôi. Lọc: type (DEPOSIT | FREEZE | PAYOUT | REFUND | RELEASE), status, from / to (giờ Việt Nam).
        /// Mỗi giao dịch có balanceChange: + tiền vào, - tiền ra, 0 nếu chỉ dịch chuyển tiền đang tạm giữ
        /// </summary>
        [HttpGet("transactions")]
        public async Task<IActionResult> GetMyTransactions([FromQuery] WalletTransactionFilterRequest filter)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetMyTransactionsAsync(userId, filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thu nhập của chủ sân trong kỳ (from / to theo giờ Việt Nam, mặc định 30 ngày): tiền đặt sân đang giữ (chưa tới hạn chuyển),
        /// tiền đặt sân / phí hủy đã nhận, phí nền tảng, phí tham gia giải, tiền thưởng đã trả, quỹ thưởng đang giữ, doanh thu tiền mặt tại quầy
        /// </summary>
        [HttpGet("owner/earnings")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GetOwnerEarnings([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.GetOwnerEarningsAsync(ownerId, from, to);
            return StatusCode(res.StatusCode, res);
        }
    }
}
