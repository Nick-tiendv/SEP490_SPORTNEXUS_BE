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

        /// <summary>Các lượt đẩy tin đã bán (lọc targetType, activeOnly)</summary>
        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] string? targetType, [FromQuery] bool activeOnly = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var res = await _service.GetPromotionsAsync(null, targetType, activeOnly, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }
    }
}
