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
    /// Admin quản lý cơ sở thể thao: xem toàn bộ, duyệt / từ chối cơ sở mới, khóa / mở khóa cơ sở vi phạm, thống kê
    /// </summary>
    [Route("api/v1/admin/facilities")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminFacilityController : ControllerBase
    {
        private readonly IAdminFacilityService _service;

        public AdminFacilityController(IAdminFacilityService service)
        {
            _service = service;
        }

        /// <summary>
        /// Danh sách toàn bộ cơ sở. Lọc: keyword (tên / địa chỉ cơ sở, tên / SĐT / email chủ sân), ownerId,
        /// status (ACTIVE | INACTIVE), approvalStatus (PENDING | APPROVED | REJECTED), isLocked, isDeleted.
        /// sortBy: newest | oldest | name | rating | bookings. Có phân trang
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetFacilities([FromQuery] AdminFacilityFilterRequest filter)
        {
            var res = await _service.GetFacilitiesAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thống kê cơ sở: số lượng theo trạng thái / kiểm duyệt / khóa, cơ sở mới trong tháng, phân bố khu vực,
        /// top doanh thu, top đánh giá, bị khiếu nại nhiều nhất
        /// </summary>
        [HttpGet("statistics")]
        public async Task<IActionResult> GetStatistics()
        {
            var res = await _service.GetStatisticsAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Cơ sở đang hoạt động có doanh thu (chủ sân thực nhận) và tỷ lệ lấp đầy thấp nhất trong 'days' ngày gần nhất (1 - 90, mặc định 30),
        /// tối đa 'limit' cơ sở (1 - 50, mặc định 10). Kèm thông tin chủ sân, số đơn, cờ đang chạy gói đẩy tin, lần gợi ý gần nhất
        /// </summary>
        [HttpGet("low-revenue")]
        public async Task<IActionResult> GetLowRevenue([FromServices] IAdminDashboardService dashboard, [FromQuery] int days = 30, [FromQuery] int limit = 10)
        {
            var res = await dashboard.GetLowRevenueFacilitiesAsync(days, limit);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Gợi ý chủ sân mua gói đẩy tin (loại FACILITY) cho cơ sở: gửi thông báo có deep-link
        /// (ReferenceType = PROMOTION_RECOMMENDATION; FE gọi GET /api/v1/promotions/recommendations/{referenceId} để mở màn mua gói)
        /// </summary>
        [HttpPost("{facilityId:guid}/recommend-promotion")]
        public async Task<IActionResult> RecommendPromotion(Guid facilityId, [FromBody] RecommendPromotionRequest request, [FromServices] IPromotionService promotions)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var res = await promotions.RecommendAsync(adminId, facilityId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chi tiết cơ sở (kể cả đã xóa): chủ sân, sân con, tiện ích, ảnh, thông tin duyệt / khóa,
        /// thống kê đơn đặt, doanh thu, khiếu nại, giải đấu
        /// </summary>
        [HttpGet("{facilityId:guid}")]
        public async Task<IActionResult> GetDetail(Guid facilityId)
        {
            var res = await _service.GetFacilityDetailAsync(facilityId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Duyệt cơ sở: cơ sở hiện công khai và nhận đặt sân; chủ sân nhận thông báo</summary>
        [HttpPatch("{facilityId:guid}/approve")]
        public async Task<IActionResult> Approve(Guid facilityId)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.ApproveAsync(adminId, facilityId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Từ chối cơ sở đang chờ duyệt (bắt buộc lý do). Chủ sân nhận thông báo; khi chủ sân sửa lại thông tin,
        /// cơ sở tự động về trạng thái chờ duyệt
        /// </summary>
        [HttpPatch("{facilityId:guid}/reject")]
        public async Task<IActionResult> Reject(Guid facilityId, [FromBody] RejectFacilityRequest request)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.RejectAsync(adminId, facilityId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Khóa cơ sở vi phạm (bắt buộc lý do): ẩn khỏi tìm kiếm, chặn đặt mới, chủ sân không tự mở lại được.
        /// cancelUpcomingBookings = true: hủy và hoàn tiền 100% mọi đơn sắp tới
        /// </summary>
        [HttpPatch("{facilityId:guid}/lock")]
        public async Task<IActionResult> Lock(Guid facilityId, [FromBody] LockFacilityRequest request)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.LockAsync(adminId, facilityId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Mở khóa cơ sở; chủ sân nhận thông báo</summary>
        [HttpPatch("{facilityId:guid}/unlock")]
        public async Task<IActionResult> Unlock(Guid facilityId)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.UnlockAsync(adminId, facilityId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thống kê từng sân con của cơ sở trong kỳ (from / to: yyyy-MM-dd giờ Việt Nam, mặc định 30 ngày gần nhất, tối đa 366 ngày):
        /// mỗi sân con có môn, số đơn (không hủy / đã hủy / sắp tới), doanh thu (đơn đã thanh toán / check-in + phí hủy giữ lại),
        /// số ca mở bán / đã đặt, tỷ lệ lấp đầy. Cùng cách tính với dashboard chủ sân
        /// </summary>
        [HttpGet("{facilityId:guid}/courts/statistics")]
        public async Task<IActionResult> GetCourtStatistics(Guid facilityId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            var res = await _service.GetCourtStatisticsAsync(facilityId, from, to);
            return StatusCode(res.StatusCode, res);
        }

        private bool TryGetAdminId(out Guid adminId) =>
            Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out adminId);
    }
}
