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
    /// Admin quản lý kèo LFG: xem toàn bộ, chi tiết (người tham gia, booking, giao dịch), thống kê, hủy kèo vi phạm
    /// </summary>
    [Route("api/v1/admin/lfgs")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminLfgController : ControllerBase
    {
        private readonly IAdminLfgService _service;

        public AdminLfgController(IAdminLfgService service)
        {
            _service = service;
        }

        /// <summary>
        /// Danh sách toàn bộ kèo. Lọc: status (all | open | filled | cancelled | expired), hostId, facilityId, categoryId,
        /// fromDate / toDate (giờ chơi), keyword (tên / SĐT chủ kèo, tên cơ sở, mô tả); có phân trang
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetCards([FromQuery] AdminLfgFilterRequest filter)
        {
            var res = await _service.GetCardsAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thống kê kèo: tổng / đang mở / đủ người / bị hủy / quá hạn, tỷ lệ lấp đầy, tiền đang giữ, môn được ghép nhiều nhất
        /// </summary>
        [HttpGet("statistics")]
        public async Task<IActionResult> GetStatistics()
        {
            var res = await _service.GetStatisticsAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chi tiết kèo: chủ kèo, người tham gia (mọi trạng thái), đơn đặt sân và toàn bộ giao dịch liên quan
        /// </summary>
        [HttpGet("{cardId:guid}")]
        public async Task<IActionResult> GetCardDetail(Guid cardId)
        {
            var res = await _service.GetCardDetailAsync(cardId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Hủy kèo vi phạm (bắt buộc lý do): người tham gia được hoàn 100%, mọi người nhận thông báo.
        /// cancelBooking = true để hủy luôn đơn đặt sân của chủ kèo (hoàn tiền sân theo bookingRefundPercentage)
        /// </summary>
        [HttpPost("{cardId:guid}/cancel")]
        public async Task<IActionResult> CancelCard(Guid cardId, [FromBody] AdminCancelLfgRequest request)
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(idClaim, out var adminId)) return Unauthorized();

            var res = await _service.CancelCardAsync(adminId, cardId, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
