using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/owner/dashboard")]
    [ApiController]
    [Authorize(Roles = "Owner")]
    public class OwnerDashboardController : ControllerBase
    {
        private readonly IOwnerDashboardService _service;

        public OwnerDashboardController(IOwnerDashboardService service)
        {
            _service = service;
        }

        /// <summary>
        /// Thống kê kinh doanh của chủ sân trong khoảng ngày (giờ Việt Nam, mặc định 30 ngày gần nhất, tối đa 366 ngày):
        /// doanh thu (đơn đã thanh toán + phí hủy, online / tại quầy), số đơn, tỷ lệ hủy, tỷ lệ lấp đầy ca,
        /// doanh thu theo ngày / sân con / cơ sở, khung giờ và thứ đông khách. facilityId bỏ trống = gộp mọi cơ sở
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] OwnerDashboardRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var ownerId)) return Unauthorized();
            var res = await _service.GetDashboardAsync(ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Doanh thu thực nhận theo kỳ: groupBy = day | month | quarter | year, compareMode = previous_period | same_period_last_year.
        /// Ghi nhận lúc tiền về ví (đơn chơi xong, phí hủy giữ lại, lệ phí giải), không tính đơn vãng lai trả tiền mặt.
        /// facilityId bỏ trống = gộp mọi cơ sở
        /// </summary>
        [HttpGet("revenue-stats")]
        public async Task<IActionResult> RevenueStats([FromQuery] RevenueStatsRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var ownerId)) return Unauthorized();
            var res = await _service.GetRevenueStatsAsync(ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Biểu đồ doanh thu theo sân con: [{ courtName, revenue }], xếp doanh thu giảm dần.
        /// Cùng cách tính và tham số (facilityId, from, to) với RevenueByCourt của GET /api/v1/owner/dashboard
        /// </summary>
        [HttpGet("revenue-by-court")]
        public async Task<IActionResult> RevenueByCourt([FromQuery] OwnerDashboardRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var ownerId)) return Unauthorized();
            var res = await _service.GetRevenueByCourtAsync(ownerId, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
