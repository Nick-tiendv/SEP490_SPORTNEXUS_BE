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

        // =========================================================================
        // ROLE PLAYER / USER (PART 1)
        // =========================================================================

        /// <summary>
        /// Lấy danh sách các lý do báo cáo / khiếu nại mẫu (có thể lọc theo targetType: BOOKING, FACILITY, USER, COMMUNITY_POST, POST_COMMENT, MATCH, FACILITY_REVIEW).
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

        // =========================================================================
        // ROLE COURTOWNER (PART 2)
        // =========================================================================

        /// <summary>
        /// [CourtOwner] Xem danh sách các đơn khiếu nại / báo cáo của khách tại các cụm sân thuộc sở hữu của mình (hỗ trợ lọc theo FacilityId, CourtId, Status, TargetType, Từ khóa).
        /// </summary>
        [HttpGet("owner")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GetOwnerReports([FromQuery] OwnerReportFilterRequest filter)
        {
            var ownerId = GetCurrentUserId();
            if (ownerId == Guid.Empty) return Unauthorized();

            var response = await _reportService.GetOwnerReportsAsync(ownerId, filter);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// [CourtOwner] Xem chi tiết một đơn khiếu nại gửi tới cụm sân của mình.
        /// </summary>
        [HttpGet("owner/{reportId:guid}")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GetOwnerReportDetail(Guid reportId)
        {
            var ownerId = GetCurrentUserId();
            if (ownerId == Guid.Empty) return Unauthorized();

            var response = await _reportService.GetOwnerReportDetailAsync(ownerId, reportId);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// [CourtOwner] Chủ sân gửi nội dung giải trình và đính kèm hình ảnh bằng chứng đối với khiếu nại của khách (chuyển trạng thái sang OWNER_RESPONDED để Admin xem xét).
        /// </summary>
        [HttpPost("owner/{reportId:guid}/respond")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> RespondToReport(Guid reportId, [FromBody] OwnerRespondReportRequest request)
        {
            var ownerId = GetCurrentUserId();
            if (ownerId == Guid.Empty) return Unauthorized();

            var response = await _reportService.RespondToReportAsync(ownerId, reportId, request);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// [CourtOwner] Chủ sân chủ động đồng ý giải quyết khiếu nại và hoàn tiền ngay cho khách (không cần chờ Admin phân xử).
        /// </summary>
        [HttpPost("owner/{reportId:guid}/accept-refund")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> OwnerAcceptRefund(Guid reportId, [FromBody] OwnerAcceptRefundReportRequest? request)
        {
            var ownerId = GetCurrentUserId();
            if (ownerId == Guid.Empty) return Unauthorized();

            var response = await _reportService.OwnerAcceptRefundAsync(ownerId, reportId, request);
            return StatusCode(response.StatusCode, response);
        }

        // =========================================================================
        // ROLE ADMIN (PART 3)
        // =========================================================================

        /// <summary>
        /// [Admin] Xem và tra cứu toàn bộ đơn khiếu nại / báo cáo trên toàn hệ thống (hỗ trợ lọc theo FacilityId, OwnerId, ReporterId, TargetUserId, Status, TargetType, HasOwnerResponded, Từ khóa).
        /// </summary>
        [HttpGet("admin")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAdminReports([FromQuery] AdminReportFilterRequest filter)
        {
            var response = await _reportService.GetAdminReportsAsync(filter);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// [Admin] Thống kê tổng quan khiếu nại toàn sàn (tỷ lệ giải quyết, tổng tiền hoàn trả do tranh chấp, thống kê theo lý do & Top cụm sân bị khiếu nại nhiều nhất).
        /// </summary>
        [HttpGet("admin/statistics")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAdminReportStatistics([FromQuery] AdminReportStatisticsFilterRequest filter)
        {
            var response = await _reportService.GetAdminReportStatisticsAsync(filter);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// [Admin] Xem chi tiết đầy đủ một đơn khiếu nại bất kỳ trên hệ thống.
        /// </summary>
        [HttpGet("admin/{reportId:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAdminReportDetail(Guid reportId)
        {
            var response = await _reportService.GetAdminReportDetailAsync(reportId);
            return StatusCode(response.StatusCode, response);
        }

        /// <summary>
        /// [Admin] Ra phán quyết giải quyết khiếu nại/báo cáo (REFUND: Hoàn tiền tự động về ví khách theo %, RESOLVE_NO_REFUND: Xử lý vi phạm / trừ điểm FairPlay / xóa bài viết không hoàn tiền, REJECT: Bác bỏ khiếu nại, FORCE_MAJEURE: Bất khả kháng do thời tiết, chủ sân giữ tiền, khách nhận mã giảm 5%).
        /// </summary>
        [HttpPost("admin/{reportId:guid}/resolve")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AdminResolveReport(Guid reportId, [FromBody] AdminResolveReportRequest request)
        {
            var adminId = GetCurrentUserId();
            if (adminId == Guid.Empty) return Unauthorized();

            var response = await _reportService.AdminResolveReportAsync(adminId, reportId, request);
            return StatusCode(response.StatusCode, response);
        }
    }
}

