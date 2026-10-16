using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/facilities")]
    [ApiController]
    public class FacilityController : ControllerBase
    {
        private readonly IFacilityService _service;
        public FacilityController(IFacilityService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> Search([FromQuery] double? lat, [FromQuery] double? lng, [FromQuery] double? radius, [FromQuery] Guid? categoryId, [FromQuery] Guid? amenityId, [FromQuery] string? status)
        {
            var res = await _service.SearchFacilitiesAsync(lat, lng, radius, categoryId, amenityId, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tìm kiếm / lọc sân: từ khóa (tên, khu vực), môn, tiện ích, khoảng giá, điểm đánh giá, "gần tôi" (lat/lng + radiusKm).
        /// sortBy: distance | price_asc | price_desc | rating | newest. Có phân trang.
        /// </summary>
        [HttpGet("search")]
        public async Task<IActionResult> SearchAdvanced([FromQuery] FacilitySearchRequest request)
        {
            var res = await _service.SearchFacilitiesAdvancedAsync(request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xem danh sách đánh giá của sân (kèm điểm trung bình và phân bố số sao). Lọc theo số sao bằng ?rating=1..5
        /// </summary>
        [HttpGet("{facilityId:guid}/reviews")]
        public async Task<IActionResult> GetReviews(Guid facilityId, [FromQuery] int? rating, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
        {
            var res = await _service.GetFacilityReviewsAsync(facilityId, rating, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("my-facilities")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GetMyFacilities()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.GetMyFacilitiesAsync(ownerId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetDetails(Guid id)
        {
            // Không bắt buộc đăng nhập; nếu có token thì chủ sân / Admin xem được cả cơ sở đang chờ duyệt hoặc bị khóa
            Guid? viewerId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null;
            var res = await _service.GetFacilityDetailsAsync(id, viewerId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{facilityId:guid}/bookings")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> GetFacilityBookings(Guid facilityId, [FromQuery] DateTime? date, [FromQuery] string? status)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.GetFacilityBookingsAsync(facilityId, ownerId, date, status, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> Create([FromBody] CreateFacilityRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.CreateFacilityAsync(ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Owner,Admin")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateFacilityRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.UpdateFacilityAsync(id, ownerId, request, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }
    }
}
