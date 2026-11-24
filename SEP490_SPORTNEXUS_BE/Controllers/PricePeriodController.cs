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
    /// Đợt giá đặc biệt (Lễ / Tết / Sale theo ngày) của cơ sở, chỉ chủ sân của cơ sở. Tạo / sửa / xóa đợt thì đổi giá các ca trống
    /// trong đợt (ca đã có khách / đang khóa giữ giá cũ); job tự sinh ca và "Áp dụng lại từ ngày" cũng dùng giá đợt
    /// </summary>
    [Route("api/v1/facilities/{facilityId:guid}/price-periods")]
    [ApiController]
    [Authorize(Roles = "Owner")]
    public class PricePeriodController : ControllerBase
    {
        private readonly IPricePeriodService _service;
        public PricePeriodController(IPricePeriodService service) => _service = service;

        /// <summary>Danh sách đợt giá có giao với khoảng ngày [from, to] (giờ Việt Nam), lọc theo sân con (gồm cả đợt áp dụng toàn cơ sở)</summary>
        [HttpGet]
        public async Task<IActionResult> Get(Guid facilityId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] Guid? courtId)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _service.GetAsync(facilityId, ownerId, from, to, courtId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost]
        public async Task<IActionResult> Create(Guid facilityId, [FromBody] PricePeriodRequest request)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _service.CreateAsync(facilityId, ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPut("{id:guid}")]
        public async Task<IActionResult> Update(Guid facilityId, Guid id, [FromBody] PricePeriodRequest request)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _service.UpdateAsync(facilityId, id, ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid facilityId, Guid id)
        {
            if (!TryGetUserId(out var ownerId)) return Unauthorized();
            var res = await _service.DeleteAsync(facilityId, id, ownerId);
            return StatusCode(res.StatusCode, res);
        }

        private bool TryGetUserId(out Guid userId) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
    }
}
