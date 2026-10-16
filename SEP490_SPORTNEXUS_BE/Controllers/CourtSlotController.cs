using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/courts")]
    [ApiController]
    public class CourtSlotController : ControllerBase
    {
        private readonly ICourtSlotService _service;
        public CourtSlotController(ICourtSlotService service)
        {
            _service = service;
        }

        /// <summary>Lưới ca của sân con trong 1 ngày (ngày theo giờ Việt Nam, mặc định hôm nay)</summary>
        [HttpGet("{courtId:guid}/slots")]
        public async Task<IActionResult> GetSlots(Guid courtId, [FromQuery] DateTime? date)
        {
            var res = await _service.GetTimeGridAsync(courtId, date ?? default);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sinh ca hàng loạt theo giờ Việt Nam. OpenTime / CloseTime bỏ trống = giờ mở cửa của cơ sở;
        /// Price bỏ trống = giá mặc định của sân con; priceRules = giá riêng theo khung giờ / thứ
        /// </summary>
        [HttpPost("{courtId:guid}/slots/generate")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GenerateSlots(Guid courtId, [FromBody] GenerateCourtSlotsRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.GenerateCourtSlotsAsync(courtId, ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xóa 1 ca chưa bắt đầu và chưa có người đặt</summary>
        [HttpDelete("/api/v1/slots/{slotId:guid}")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> DeleteSlot(Guid slotId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.DeleteSlotAsync(slotId, ownerId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        [HttpPut("/api/v1/slots/{slotId:guid}/status")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> UpdateSlotStatus(Guid slotId, [FromBody] UpdateSlotStatusRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.UpdateSlotStatusAsync(slotId, ownerId, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }
    }
}
