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
        private readonly IVoucherService _voucherService;
        public WalletController(IWalletService service, IVoucherService voucherService)
        {
            _service = service;
            _voucherService = voucherService;
        }

        [HttpGet]
        public async Task<IActionResult> GetMyWallet()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetMyWalletAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Trạng thái 1 lần nạp tiền qua PayOS (PENDING_PAYMENT | SUCCESS | CANCELLED | EXPIRED | FAILED)</summary>
        [HttpGet("deposits/{orderCode}")]
        public async Task<IActionResult> GetDeposit(string orderCode)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.GetDepositAsync(userId, orderCode);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Hủy yêu cầu nạp tiền chưa thanh toán</summary>
        [HttpPost("deposits/{orderCode}/cancel")]
        public async Task<IActionResult> CancelDeposit(string orderCode)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.CancelDepositAsync(userId, orderCode);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Nạp tiền thật qua PayOS: trả về link / mã VietQR, tiền vào ví khi chuyển khoản xong (PayOS gọi webhook).
        /// Chưa cấu hình PayOS thì trả 503
        /// </summary>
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
        /// Mã giảm giá trong ví của tôi (mới nhất trước), vd mã đền bù khi chủ sân hủy đơn. status: ACTIVE | USED | EXPIRED (bỏ trống = tất cả);
        /// mã ACTIVE đã quá hạn trả về EXPIRED
        /// </summary>
        [HttpGet("vouchers")]
        public async Task<IActionResult> GetMyVouchers([FromQuery] string? status)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _voucherService.GetMyVouchersAsync(userId, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chi tiết 1 giao dịch trong ví của tôi</summary>
        [HttpGet("transactions/{transactionId:guid}")]
        public async Task<IActionResult> GetMyTransaction(Guid transactionId)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.GetMyTransactionAsync(userId, transactionId);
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
