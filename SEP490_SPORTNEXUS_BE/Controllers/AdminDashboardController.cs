using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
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
    }
}
