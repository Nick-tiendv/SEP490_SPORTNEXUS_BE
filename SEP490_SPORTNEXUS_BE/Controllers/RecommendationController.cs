using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Gợi ý trên trang chủ theo khảo sát người chơi (gợi ý kèo: GET /api/v1/lfgs/recommended)</summary>
    [Route("api/v1/recommendations")]
    [ApiController]
    [Authorize]
    public class RecommendationController : ControllerBase
    {
        private readonly IRecommendationService _service;
        public RecommendationController(IRecommendationService service) { _service = service; }

        /// <summary>Sân có ca trống trong 7 ngày tới, đúng môn, khung giờ rảnh, bán kính và mức giá đã khai</summary>
        [HttpGet("courts")]
        public async Task<IActionResult> Courts([FromQuery] int limit = 10)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetCourtSuggestionsAsync(userId, limit);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Giải đang mở đăng ký đúng môn, cấp độ hợp với Elo của bạn</summary>
        [HttpGet("tournaments")]
        public async Task<IActionResult> Tournaments([FromQuery] int limit = 10)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetTournamentSuggestionsAsync(userId, limit);
            return StatusCode(res.StatusCode, res);
        }
    }
}
