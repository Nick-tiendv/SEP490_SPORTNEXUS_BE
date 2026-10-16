using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [ApiController]
    [Route("api/v1/reports")]
    public class ReportController : ControllerBase
    {
        private readonly IReportService _reportService;

        public ReportController(IReportService reportService)
        {
            _reportService = reportService;
        }

        private Guid GetCurrentUserId()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(userIdStr, out var userId) ? userId : Guid.Empty;
        }

        private string GetCurrentUserRole()
        {
            return User.FindFirstValue(ClaimTypes.Role) ?? "Player";
        }

        /// <summary>
        /// Lấy danh sách các lý do báo cáo / khiếu nại mẫu (có thể lọc theo targetType: BOOKING, FACILITY, USER, COMMUNITY_POST).
        /// </summary>
        [HttpGet("reasons")]
        [AllowAnonymous]
        public IActionResult GetReportReasons([FromQuery] string? targetType)
        {
            var response = _reportService.GetReportReasons(targetType);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// Người chơi gửi đơn báo cáo / khiếu nại mới (đơn đặt sân, cụm sân, người chơi khác hoặc bài viết cộng đồng).
        /// </summary>
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> CreateReport([FromBody] CreateReportRequest request)
        {
            var userId = GetCurrentUserId();
            if (userId == Guid.Empty) return Unauthorized();

            var response = await _reportService.CreateReportAsync(userId, request);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// Xem danh sách các đơn báo cáo / khiếu nại do chính mình đã gửi.
        /// </summary>
        [HttpGet("my-reports")]
        [Authorize]
        public async Task<IActionResult> GetMyReports([FromQuery] string? status, [FromQuery] string? targetType)
        {
            var userId = GetCurrentUserId();
            if (userId == Guid.Empty) return Unauthorized();

            var response = await _reportService.GetMyReportsAsync(userId, status, targetType);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// Xem chi tiết một đơn báo cáo / khiếu nại (bao gồm tiến độ xử lý, giải trình của chủ sân và kết luận của Admin).
        /// </summary>
        [HttpGet("{reportId:guid}")]
        [Authorize]
        public async Task<IActionResult> GetReportDetail(Guid reportId)
        {
            var userId = GetCurrentUserId();
            if (userId == Guid.Empty) return Unauthorized();

            var role = GetCurrentUserRole();
            var response = await _reportService.GetReportDetailAsync(userId, role, reportId);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// Cập nhật nội dung mô tả, hình ảnh bằng chứng hoặc mức hoàn tiền mong muốn (chỉ khi đơn đang ở trạng thái PENDING).
        /// </summary>
        [HttpPut("{reportId:guid}")]
        [Authorize]
        public async Task<IActionResult> UpdateReport(Guid reportId, [FromBody] UpdateReportRequest request)
        {
            var userId = GetCurrentUserId();
            if (userId == Guid.Empty) return Unauthorized();

            var response = await _reportService.UpdateReportAsync(userId, reportId, request);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// Người chơi chủ động rút lại đơn khiếu nại (khi đã tự thương lượng / giải quyết xong với chủ sân).
        /// </summary>
        [HttpPost("{reportId:guid}/withdraw")]
        [Authorize]
        public async Task<IActionResult> WithdrawReport(Guid reportId, [FromBody] WithdrawReportRequest? request)
        {
            var userId = GetCurrentUserId();
            if (userId == Guid.Empty) return Unauthorized();

            var response = await _reportService.WithdrawReportAsync(userId, reportId, request);
            return StatusCode(response.StatusCode, response);
        }
    }
}

