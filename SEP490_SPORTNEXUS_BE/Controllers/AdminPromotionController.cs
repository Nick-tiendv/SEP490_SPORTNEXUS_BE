using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Admin quản lý gói đẩy tin và xem các lượt đã bán</summary>
    [Route("api/v1/admin/promotions")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminPromotionController : ControllerBase
    {
        private readonly IPromotionService _service;
        public AdminPromotionController(IPromotionService service) { _service = service; }

        [HttpGet("packages")]
        public async Task<IActionResult> GetPackages([FromQuery] string? targetType)
        {
            var res = await _service.GetPackagesAsync(targetType, includeInactive: true);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("packages")]
        public async Task<IActionResult> CreatePackage([FromBody] PromotionPackageRequest request)
        {
            var res = await _service.CreatePackageAsync(request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPut("packages/{id:guid}")]
        public async Task<IActionResult> UpdatePackage(Guid id, [FromBody] PromotionPackageRequest request)
        {
            var res = await _service.UpdatePackageAsync(id, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpDelete("packages/{id:guid}")]
        public async Task<IActionResult> DeletePackage(Guid id)
        {
            var res = await _service.DeletePackageAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Các lượt đẩy tin đã bán. Lọc: targetType, activeOnly, status (ACTIVE | SCHEDULED | EXPIRED | CANCELLED), keyword (chủ sân / gói / cơ sở / giải).
        /// data.summary: số lượt theo trạng thái + doanh thu ròng theo bộ lọc (không phụ thuộc trang, không tính status / activeOnly)
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] AdminPromotionFilterRequest filter)
        {
            filter ??= new AdminPromotionFilterRequest();
            var res = await _service.GetPromotionsAsync(null, filter.TargetType, filter.ActiveOnly, filter.Page, filter.PageSize, filter.Status, filter.Keyword);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Gỡ 1 lượt đẩy tin (vi phạm...): kết thúc ngay, hoàn phần ngày chưa dùng về ví chủ sân, báo chủ sân. Bắt buộc lý do</summary>
        [HttpPatch("{id:guid}/end")]
        public async Task<IActionResult> End(Guid id, [FromBody] EndPromotionRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var res = await _service.EndPromotionAsync(adminId, id, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
