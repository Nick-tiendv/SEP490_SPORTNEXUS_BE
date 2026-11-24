using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Dashboard tổng của Admin</summary>
    [Route("api/v1/admin/dashboard")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminDashboardController : ControllerBase
    {
        private readonly IAdminDashboardService _service;
        public AdminDashboardController(IAdminDashboardService service) { _service = service; }

        /// <summary>Tổng quan hệ thống trong kỳ (mặc định 30 ngày gần nhất, ngày theo giờ Việt Nam, yyyy-MM-dd)</summary>
        [HttpGet]
        public async Task<IActionResult> Overview([FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
        {
            var res = await _service.GetOverviewAsync(fromDate, toDate);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Doanh thu nền tảng theo kỳ: groupBy = day | month | quarter | year, compareMode = previous_period | same_period_last_year.
        /// Trả chuỗi kỳ hiện tại + kỳ so sánh, tổng / GMV / thực thu / tăng trưởng và doanh thu theo nguồn.
        /// TotalRevenue khớp PlatformRevenue của thống kê dòng tiền (GET /api/v1/admin/wallets/statistics) cùng khoảng ngày
        /// </summary>
        [HttpGet("revenue-stats")]
        public async Task<IActionResult> RevenueStats([FromQuery] RevenueStatsRequest request)
        {
            var res = await _service.GetRevenueStatsAsync(request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Biểu đồ so sánh doanh thu nền tảng Quý này (đầu quý tới hôm nay) với Quý trước (cùng số ngày tính từ đầu quý),
        /// kèm % tăng trưởng. Cùng định nghĩa doanh thu với revenue-stats
        /// </summary>
        [HttpGet("quarter-comparison")]
        public async Task<IActionResult> QuarterComparison()
        {
            var res = await _service.GetQuarterComparisonAsync();
            return StatusCode(res.StatusCode, res);
        }
    }
}
