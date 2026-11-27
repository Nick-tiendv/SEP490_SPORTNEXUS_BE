using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>
    /// Admin quản lý ví: xem mọi ví và giao dịch, điều chỉnh số dư (bắt buộc lý do), thống kê dòng tiền,
    /// chạy ngay việc chuyển tiền đặt sân đến hạn cho chủ sân
    /// </summary>
    [Route("api/v1/admin/wallets")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminWalletController : ControllerBase
    {
        private readonly IAdminWalletService _service;
        private readonly IWalletReconciliationService _reconciliation;

        public AdminWalletController(IAdminWalletService service, IWalletReconciliationService reconciliation)
        {
            _service = service;
            _reconciliation = reconciliation;
        }

        /// <summary>
        /// Đối soát ví (chỉ đọc): Balance so với tổng giao dịch, FrozenBalance so với tiền đang giữ thật, ví âm.
        /// Mặc định chỉ trả ví có vấn đề; includeAll = true trả mọi ví; userId để xem 1 ví
        /// </summary>
        [HttpGet("reconciliation")]
        public async Task<IActionResult> GetReconciliation([FromQuery] Guid? userId, [FromQuery] bool includeAll = false)
        {
            var res = await _reconciliation.ReconcileAsync(userId, includeAll);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Danh sách ví. Lọc: keyword (tên / email / SĐT), role (Player | Owner | Admin), negative (ví âm). sortBy: balance_desc | balance_asc | frozen_desc | recent</summary>
        [HttpGet]
        public async Task<IActionResult> GetWallets([FromQuery] AdminWalletFilterRequest filter)
        {
            var res = await _service.GetWalletsAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thống kê dòng tiền (from / to theo giờ Việt Nam, mặc định 30 ngày): tổng số dư / tiền tạm giữ, tiền đặt sân đang giữ,
        /// nạp tiền, giá trị đặt sân, hoàn tiền, tiền chủ sân nhận, doanh thu nền tảng, phí giải, tiền thưởng, theo ngày và theo loại giao dịch
        /// </summary>
        [HttpGet("statistics")]
        public async Task<IActionResult> GetStatistics([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            var res = await _service.GetStatisticsAsync(from, to);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Mọi giao dịch. Lọc: userId, referenceId (mã đơn / giải / kèo), type, status, minAmount, from / to</summary>
        [HttpGet("transactions")]
        public async Task<IActionResult> GetTransactions([FromQuery] AdminWalletTransactionFilterRequest filter)
        {
            var res = await _service.GetTransactionsAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>% hoa hồng nền tảng trên đơn đặt sân (mặc định 5%)</summary>
        [HttpGet("settings/commission")]
        public async Task<IActionResult> GetCommission()
        {
            var res = await _service.GetCommissionAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Đổi % hoa hồng (0 - 50); áp dụng cho các đơn được chuyển tiền cho chủ sân từ thời điểm này</summary>
        [HttpPut("settings/commission")]
        public async Task<IActionResult> UpdateCommission([FromBody] CommissionSettingRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var res = await _service.UpdateCommissionAsync(adminId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chạy ngay việc chuyển tiền đặt sân đến hạn cho chủ sân (worker vẫn tự chạy định kỳ)</summary>
        [HttpPost("settlements/run")]
        public async Task<IActionResult> RunSettlement()
        {
            var res = await _service.RunSettlementAsync(Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId) ? adminId : null);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chi tiết ví của 1 tài khoản: số dư, tổng nạp, tổng tiền vào / ra, 20 giao dịch gần nhất</summary>
        [HttpGet("{userId:guid}")]
        public async Task<IActionResult> GetWalletDetail(Guid userId)
        {
            var res = await _service.GetWalletDetailAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Điều chỉnh số dư (amount dương = cộng, âm = trừ), bắt buộc lý do; người dùng nhận thông báo</summary>
        [HttpPost("{userId:guid}/adjust")]
        public async Task<IActionResult> Adjust(Guid userId, [FromBody] AdjustWalletRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var res = await _service.AdjustBalanceAsync(adminId, userId, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
