using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Chủ sân mua gói đẩy cơ sở / giải đấu lên đầu danh sách (trả bằng ví)</summary>
    [Route("api/v1/promotions")]
    [ApiController]
    public class PromotionController : ControllerBase
    {
        private readonly IPromotionService _service;
        public PromotionController(IPromotionService service) { _service = service; }

        /// <summary>Các gói đang bán (targetType: FACILITY | TOURNAMENT)</summary>
        [HttpGet("packages")]
        public async Task<IActionResult> GetPackages([FromQuery] string? targetType)
        {
            var res = await _service.GetPackagesAsync(targetType, includeInactive: false);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Mua gói cho 1 cơ sở / giải đấu của mình; đang có lượt chạy thì nối thêm thời hạn</summary>
        [HttpPost]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> Purchase([FromBody] PurchasePromotionRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var ownerId)) return Unauthorized();
            var res = await _service.PurchaseAsync(ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Gợi ý mua gói đẩy tin Admin gửi (mở từ thông báo PROMOTION_RECOMMENDATION): gói + cơ sở để vào màn mua gói đã chọn sẵn</summary>
        [HttpGet("recommendations/{id:guid}")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GetRecommendation(Guid id)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var ownerId)) return Unauthorized();
            var res = await _service.GetRecommendationAsync(ownerId, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Các lượt đẩy tin đã mua</summary>
        [HttpGet("mine")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GetMine([FromQuery] bool activeOnly = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var ownerId)) return Unauthorized();
            var res = await _service.GetPromotionsAsync(ownerId, null, activeOnly, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }
    }
}
